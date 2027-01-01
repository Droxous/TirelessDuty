using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Driving;

/// <summary>Looks whether everything is ready, and plays a duty to try it out.</summary>
internal sealed class CheckUp(App app)
{
    private const int FewSlots = 10;
    private const int WornGear = 30;

    private DutyInfo? tested;

    public IReadOnlyList<Check> Checks { get; private set; } = [];

    /// <summary>What the last test run has shown, or null.</summary>
    public TestResult? Result { get; private set; }

    public bool IsTesting => this.tested is not null;

    public void Look()
    {
        var checks = new List<Check>();
        void Add(string topic, string? problem, string good, CheckResult bad = CheckResult.Bad) =>
            checks.Add(new Check(topic, problem is null ? CheckResult.Good : bad, problem ?? good));

        Add("Walking", app.Navigation.FindProblem(), "Tireless Navigation answers");
        Add("Dodging", app.BossMod.IsAvailable ? null : "Neither Tireless Boss nor BossMod is installed, so nothing is dodged", app.BossMod.Name, CheckResult.Warning);
        Add("Fighting", app.Rotation.FindProblem(), app.Rotation.Choice.ToString());
        Add("Paths", app.Paths.All.Any(x => x.Path.IsRunnable && app.Paths.IsEnabled(x)) ? null : "There are none. Install AutoDuty and leave it on for a few minutes, until it has loaded its paths. They stay when you switch it off or remove it. You can also record your own",
            $"{app.Paths.All.Count(x => x.Path.IsRunnable && app.Paths.IsEnabled(x))} are switched on");
        if (Player.IsLoggedIn)
        {
            Add("Job", Player.Role == JobRole.None ? "Change to a combat job first" : null, $"Level {Player.Level}, item level {Player.ItemLevel}");
            Add("Gearset", Gearsets.Exists(Gearsets.Current) ? null : "You wear no gearset, so nothing can change back to it", $"Gearset {Gearsets.Current} is worn", CheckResult.Warning);
            Add("Condition of your gear", Player.WorstGear() is var worst && worst < WornGear ? $"{worst} percent. Repair it soon" : null, $"{Player.WorstGear()} percent", worst == 0 ? CheckResult.Bad : CheckResult.Warning);
            Add("Bags", Player.FreeSlots < FewSlots ? $"Only {Player.FreeSlots} free slots" : null, $"{Player.FreeSlots} free slots", CheckResult.Warning);
            foreach (var entry in app.Config.Plan)
                Add($"List: {app.Catalog.Name(entry)}", this.FindProblem(entry), "Can be played");
        }

        foreach (var setting in app.Config.Chores.Where(x => x.Times != ChoreTime.Never))
        {
            var chore = app.Session.ChoreBook[setting.Kind];
            Add($"Chore: {chore.Title}", Player.IsLoggedIn ? chore.FindProblem() : null, "Can be done", CheckResult.Warning);
        }

        this.Checks = checks;
    }

    /// <summary>Plays an easy dungeon. Returns why it can't, or null.</summary>
    public string? Start()
    {
        this.Look();
        if (TestRun.Choose(app.Catalog.Duties, Player.Level, Player.ItemLevel, x => app.Catalog.IsUnlocked(x) && app.Paths.Find(x.TerritoryId, Player.JobId) is not null) is not { } duty)
            return "There is no dungeon with Duty Support that you have unlocked, are high enough for and have a path for.";
        if (app.Session.Start([PlanEntry.Duty(duty.Id, EntryMode.Support)], new StopRules { FreeSlots = 0, Failures = 1 }, new SessionOptions { Bare = true, Loot = app.Config.Loot }) is { } problem)
            return problem;
        this.tested = duty;
        this.Result = null;
        return null;
    }

    public void Update()
    {
        if (this.tested is not { } duty || app.Session.IsRunning)
            return;
        this.tested = null;
        var session = app.Session;
        this.Result = new TestResult(duty.Name, session.Reached, session.TimesStuck, session.Defeats, DateTime.Now - session.StartedAt, session.Status);
        Messenger.Show(this.Result.IsGood ? "The test run is over, and everything worked." : "The test run is over, and something didn't work. The page Check says what.");
    }

    public string Report() => CheckReport.Write(typeof(CheckUp).Assembly.GetName().Version?.ToString() ?? "", this.Checks, this.Result,
        app.Session.Log.Lines.Where(x => x.Time >= app.Session.StartedAt));

    private string? FindProblem(PlanEntry entry)
    {
        if (app.Catalog.FindProblem(app.Catalog.Fit(entry)) is { } problem)
            return problem;
        if (entry.IsRoulette || entry.IsOpen || app.Catalog.Duty(entry.Id) is not { Kind: DutyKind.Dungeon } duty || entry.Mode == EntryMode.Matched && Player.Role != JobRole.Tank)
            return null;
        return app.Paths.Find(duty.TerritoryId, Player.JobId) is null ? "There is no path for it, so you would have to walk yourself" : null;
    }
}
