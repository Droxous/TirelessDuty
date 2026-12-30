using Dalamud.Game.Gui.PartyFinder.Types;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>
/// Watches the Party Finder while the player wants it, and joins a party when the player clicks on it. Nothing about other players
/// is kept or sent anywhere.
/// </summary>
internal sealed class PartyWatch : IDisposable
{
    private const int Sound = 6;

    private readonly App app;
    private readonly PartyPace pace = new();
    private Routine? work;

    public PartyWatch(App app)
    {
        this.app = app;
        Svc.PartyFinder.ReceiveListing += this.OnListing;
    }

    public PartyBoard Board { get; } = new();

    public bool IsOn => this.pace.IsOn;

    /// <summary>A party is being joined, or the window for recruiting opened.</summary>
    public bool IsBusy => this.work is not null;

    /// <summary>What came out of the last thing the player asked for.</summary>
    public string Result { get; private set; } = "";

    public bool WaitsForWindow => this.IsOn && !PartyWindows.IsFinderOpen;

    public int MinutesLeft => (int)Math.Ceiling(this.pace.Left(DateTime.UtcNow).TotalMinutes);

    private PartySettings Settings => this.app.Config.Parties;

    /// <summary>Returns why it can't, or null.</summary>
    public string? Start()
    {
        if (this.Settings.Wish.Duty == 0)
            return "Pick a duty first.";
        if (!Player.IsLoggedIn || Player.InDuty)
            return "That isn't possible in a duty.";
        if (!PartyWindows.OpenFinder())
            return "The Party Finder can't be opened right now.";
        this.Board.Clear();
        this.Result = "";
        this.pace.Start(DateTime.UtcNow, this.Settings.StopAfter);
        return null;
    }

    public void Stop(string reason = "")
    {
        this.pace.Stop();
        this.Result = reason;
    }

    public string? FindProblem(PartyListing party) => PartyMatch.FindProblem(party, this.Settings.Wish, new PartySeeker(Player.JobId, Player.ItemLevel));

    /// <summary>Only for a click by the player on this very party.</summary>
    public void Join(PartyListing party) => this.Begin(this.JoinSteps(party, this.Settings.Wish));

    /// <summary>Opens the game's window for recruiting. Its button is for the player.</summary>
    public void Recruit(DutyInfo duty) => this.Begin(this.RecruitSteps(duty, this.Settings.Wish));

    public void Update()
    {
        var now = DateTime.UtcNow;
        if (!Svc.ClientState.IsLoggedIn || Player.InDuty)
        {
            if (this.IsOn)
                this.Stop(Svc.ClientState.IsLoggedIn ? "Stopped, because you are in a duty." : "Stopped, because you logged out.");
            this.EndWork();
            this.Board.Clear();
            return;
        }

        if (this.pace.IsOver(now))
        {
            this.Stop("Stopped, because the time is up.");
            Messenger.Show("The Party Finder isn't watched anymore, because the time is up.");
        }

        if (this.Board.Settle(now) && this.IsOn)
            this.Tell(this.Board.TakeNew(x => this.FindProblem(x) is null).Count);
        if (this.app.Session.IsRunning)
            this.EndWork();
        if (this.work is { } steps)
        {
            if (steps.Update(now))
            {
                this.Result = steps.Problem ?? this.Result;
                this.work = null;
            }

            return;
        }

        if (this.IsOn && PartyWindows.IsFinderOpen && !PartyWindows.IsInUse && this.pace.Take(now, this.Settings.LookEvery))
        {
            this.Board.Ask(now);
            if (!PartyWindows.Refresh())
                this.Stop("Stopped, because the game can't be asked for the list. Tireless Duty may need an update.");
        }
    }

    public void Dispose()
    {
        Svc.PartyFinder.ReceiveListing -= this.OnListing;
        this.EndWork();
    }

    private void OnListing(IPartyFinderListing listing, IPartyFinderListingEventArgs args)
    {
        if (this.IsOn)
            this.Board.Receive(PartyWindows.Read(listing, DateTime.UtcNow), DateTime.UtcNow);
    }

    private void Tell(int count)
    {
        if (count == 0)
            return;
        // Neither who it is nor what they write is anybody else's business.
        var duty = this.app.Catalog.Duty(this.Settings.Wish.Duty)?.Name;
        var text = count == 1 ? $"A party for {duty} that fits is in the Party Finder." : $"{count} parties for {duty} that fit are in the Party Finder.";
        Messenger.Show(text);
        if (this.Settings.Sound)
            GameChat.Play(Sound);
        this.app.Messenger.Send(text);
    }

    private void Begin(IEnumerable<Step> steps)
    {
        if (this.IsBusy || this.app.Session.IsRunning)
            return;
        this.Result = "";
        this.work = new Routine(steps);
    }

    private void EndWork()
    {
        this.work?.Dispose();
        this.work = null;
    }

    private IEnumerable<Step> JoinSteps(PartyListing party, PartyWish wish)
    {
        const string yours = "The last click is yours, in the game's window.";
        if (GameUi.IsOpen(GameUi.YesNo))
            throw new RoutineException("Answer the question that is open first.");
        if (!PartyWindows.Open(party.Id))
            throw new RoutineException("The game can't be asked for this party. Tireless Duty may need an update.");
        yield return Step.Until(() => PartyWindows.Shows(party.Id), 6, "The game doesn't show this party. It may be gone already.");
        yield return Step.Wait(0.5);
        if (!PartyWindows.Shows(party.Id))
            throw new RoutineException("You closed the window, so you didn't join.");
        if (PartyWindows.FindProblem(party, wish) is { } problem)
            throw new RoutineException($"{problem} So you didn't join it. {yours}");
        if (!PartyWindows.PressJoin(party.Id))
            throw new RoutineException("The game doesn't let you join this party right now.");
        yield return Step.Until(() => PartyWindows.AsksToJoin(party.Id) || !PartyWindows.Shows(party.Id), 5, yours);
        yield return Step.Wait(0.3);
        // Any other question is none of this party's.
        if (PartyWindows.AsksToJoin(party.Id))
            GameUi.Answer(true);
        else if (GameUi.IsOpen(GameUi.YesNo))
            throw new RoutineException(yours);
        this.Result = "The game was asked to let you join. It says itself whether that worked.";
    }

    private IEnumerable<Step> RecruitSteps(DutyInfo duty, PartyWish wish)
    {
        if (PartyWindows.IsRecruiting)
            throw new RoutineException("You are recruiting already.");
        if (PartyWindows.IsCriteriaOpen)
            throw new RoutineException("The window for recruiting is open already. Close it first.");
        if (!PartyWindows.OpenFinder())
            throw new RoutineException("The Party Finder can't be opened right now.");
        yield return Step.Until(() => PartyWindows.IsFinderOpen, 5, "The game didn't open its Party Finder.");
        yield return Step.Wait(0.5);
        // A party for the same duty is the best source.
        var category = this.Board.Parties.FirstOrDefault(x => x.Duty == duty.Id)?.Category ?? PartyWindows.CategoryOf(duty);
        if (!PartyWindows.Recruit(duty, category, wish))
            throw new RoutineException("The game doesn't let you recruit right now.");
        yield return Step.Until(() => PartyWindows.IsCriteriaOpen, 5, "The game didn't open the window for recruiting.");
        this.Result = (PartyWindows.RecruitsFor(duty.Id) ? "" : "Pick the duty in the game's window yourself. ") +
            "Look over everything there, and then press its button. Slots, item level, password and comment are up to you.";
    }
}
