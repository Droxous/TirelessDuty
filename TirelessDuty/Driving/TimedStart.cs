using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>Starts the list at the time the player has set, after a warning.</summary>
internal sealed class TimedStart(App app)
{
    private static readonly TimeSpan Warning = TimeSpan.FromSeconds(30);

    private DateTime nextLook;
    private DateTime? startsAt;

    public bool IsWaiting => this.startsAt is not null;

    public int SecondsLeft => Math.Max(0, (int)((this.startsAt ?? DateTime.UtcNow) - DateTime.UtcNow).TotalSeconds);

    /// <summary>What is on the list for it. Nobody may be at the keyboard, so other players are left out of it.</summary>
    public static List<PlanEntry> Entries(IEnumerable<PlanEntry> plan) => [.. plan.Where(x => x.Mode != EntryMode.Matched)];

    public void Cancel() => this.startsAt = null;

    public void Update()
    {
        if (this.startsAt is { } start)
        {
            if (app.Session.IsRunning)
                this.startsAt = null;
            else if (DateTime.UtcNow >= start && Player.IsLoggedIn && Player.IsReady)
                this.Start();
            return;
        }

        if (DateTime.UtcNow < this.nextLook)
            return;
        this.nextLook = DateTime.UtcNow.AddSeconds(5);
        if (app.Session.IsRunning || !Player.IsLoggedIn || !Player.IsReady || Player.InDuty || Player.InCombat || !app.Config.Timer.IsDue(DateTime.Now, app.Config.LastTimedStart))
            return;

        app.Config.LastTimedStart = DateTime.Now;
        app.ConfigChanged();
        this.startsAt = DateTime.UtcNow + Warning;
        var text = $"The list starts in {Warning.TotalSeconds:0} seconds. /td stop keeps it from doing so.";
        Messenger.Show(text);
        Svc.Chat.Print(text, "Tireless Duty");
    }

    private void Start()
    {
        this.startsAt = null;
        var entries = Entries(app.Config.Plan);
        var problem = entries.Count == 0 ? "There is nothing on the list that can start by itself." : app.Session.Start(entries, app.Config.Rules);
        if (problem is null)
            return;
        Svc.Chat.PrintError(problem, "Tireless Duty");
        app.Messenger.Send($"The list didn't start: {problem}");
    }
}
