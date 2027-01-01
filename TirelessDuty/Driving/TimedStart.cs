using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>Starts the list at the time the player has set, after a warning.</summary>
internal sealed class TimedStart(App app)
{
    private static readonly TimeSpan Warning = TimeSpan.FromSeconds(30);

    /// <summary>What was in the way for longer than this has priority.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    /// <summary>What kept the list from starting may be over after this.</summary>
    private static readonly TimeSpan TryAgain = TimeSpan.FromMinutes(5);

    private DateTime nextLook;
    private DateTime? startsAt;

    /// <summary>What the player was told last. The same isn't told again right away.</summary>
    private (string Problem, DateTime At) told = ("", default);

    public bool IsWaiting => this.startsAt is not null;

    public int SecondsLeft => Math.Max(0, (int)((this.startsAt ?? DateTime.UtcNow) - DateTime.UtcNow).TotalSeconds);

    /// <summary>What is on the list for it. Nobody may be at the keyboard, so other players are left out of it.</summary>
    public static List<PlanEntry> Entries(IEnumerable<PlanEntry> plan) => [.. plan.Where(x => x.Mode != EntryMode.Matched)];

    public void Cancel()
    {
        if (this.startsAt is not null)
            this.Done();
    }

    /// <summary>To be called when the player changes the time, which counts for the next time and not for right now.</summary>
    public void Changed()
    {
        this.startsAt = null;
        app.Config.LastTimedStart = DateTime.Now;
    }

    public void Update()
    {
        if (this.startsAt is { } start)
        {
            // The player was faster.
            if (app.Session.IsRunning)
                this.Done();
            // It is announced again once nothing is in the way, as long as it isn't too late.
            else if (!Svc.ClientState.IsLoggedIn || DateTime.UtcNow > start + Patience)
                this.startsAt = null;
            else if (DateTime.UtcNow >= start && this.IsFree)
                this.Start();
            return;
        }

        if (DateTime.UtcNow < this.nextLook)
            return;
        this.nextLook = DateTime.UtcNow.AddSeconds(5);
        if (app.Session.IsRunning || !this.IsFree || !app.Config.Timer.IsDue(DateTime.Now, app.Config.LastTimedStart))
            return;

        this.startsAt = DateTime.UtcNow + Warning;
        var text = $"The list starts in {Warning.TotalSeconds:0} seconds. /td stop keeps it from doing so.";
        Messenger.Show(text);
        Chat.Say(text);
    }

    /// <summary>Whether neither the player nor Tireless is in the middle of something.</summary>
    private bool IsFree => Player.IsLoggedIn && Player.IsReady && !Player.InDuty && !Player.InCombat && !app.Navigation.IsUsedByOthers && !app.Quests.IsBusy;

    /// <summary>That was it for today.</summary>
    private void Done()
    {
        this.startsAt = null;
        app.Config.LastTimedStart = DateTime.Now;
        app.ConfigChanged();
    }

    private void Start()
    {
        this.startsAt = null;
        var entries = Entries(app.Config.Plan);
        var problem = entries.Count == 0 ? "There is nothing on the list that can start by itself." : app.Session.Start(entries, app.Config.Rules, new SessionOptions { Loot = app.Config.Loot, Leave = app.Config.Leave, IsAlone = true });
        if (problem is null || entries.Count == 0)
            this.Done();
        if (problem is null)
            return;
        this.nextLook = DateTime.UtcNow + TryAgain;
        if (problem == this.told.Problem && DateTime.UtcNow - this.told.At < TimeSpan.FromHours(1))
            return;
        this.told = (problem, DateTime.UtcNow);
        Chat.Complain(problem);
        app.Messenger.Send($"The list didn't start: {problem}");
    }
}
