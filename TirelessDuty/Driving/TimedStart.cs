using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>Starts the list at the time the player has set, after a warning.</summary>
internal sealed class TimedStart(App app)
{
    private static readonly TimeSpan Warning = TimeSpan.FromSeconds(30);

    /// <summary>What was in the way for longer than this has priority.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    private DateTime nextLook;
    private DateTime? startsAt;

    public bool IsWaiting => this.startsAt is not null;

    public int SecondsLeft => Math.Max(0, (int)((this.startsAt ?? DateTime.UtcNow) - DateTime.UtcNow).TotalSeconds);

    /// <summary>What is on the list for it. Nobody may be at the keyboard, so other players are left out of it.</summary>
    public static List<PlanEntry> Entries(IEnumerable<PlanEntry> plan) => [.. plan.Where(x => x.Mode != EntryMode.Matched)];

    public void Cancel() => this.startsAt = null;

    /// <summary>To be called when the player changes the time, which counts for the next time and not for right now.</summary>
    public void Changed()
    {
        this.Cancel();
        app.Config.LastTimedStart = DateTime.Now;
    }

    public void Update()
    {
        if (this.startsAt is { } start)
        {
            if (app.Session.IsRunning || !Svc.ClientState.IsLoggedIn || DateTime.UtcNow > start + Patience)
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

        app.Config.LastTimedStart = DateTime.Now;
        app.ConfigChanged();
        this.startsAt = DateTime.UtcNow + Warning;
        var text = $"The list starts in {Warning.TotalSeconds:0} seconds. /td stop keeps it from doing so.";
        Messenger.Show(text);
        Chat.Say(text);
    }

    /// <summary>Whether neither the player nor Tireless is in the middle of something.</summary>
    private bool IsFree => Player.IsLoggedIn && Player.IsReady && !Player.InDuty && !Player.InCombat && !app.Navigation.IsUsedByOthers && !app.Quests.IsBusy;

    private void Start()
    {
        this.startsAt = null;
        var entries = Entries(app.Config.Plan);
        var problem = entries.Count == 0 ? "There is nothing on the list that can start by itself." : app.Session.Start(entries, app.Config.Rules, new SessionOptions { Loot = app.Config.Loot, Leave = app.Config.Leave, IsAlone = true });
        if (problem is null)
            return;
        Chat.Complain(problem);
        app.Messenger.Send($"The list didn't start: {problem}");
    }
}
