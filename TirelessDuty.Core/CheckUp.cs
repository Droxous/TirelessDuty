using System.Text;

namespace TirelessDuty.Core;

public enum CheckResult
{
    Good,

    /// <summary>It works without it, but not as well.</summary>
    Warning,
    Bad,
}

/// <summary>One thing that was looked at.</summary>
public sealed record Check(string Topic, CheckResult Result, string Text);

/// <summary>How far a run came.</summary>
[Flags]
public enum Milestones
{
    None = 0,
    Queued = 1,
    Entered = 2,
    Walked = 4,
    Fought = 8,
    FoughtBoss = 16,
    Finished = 32,
    Left = 64,
}

/// <summary>What a test run has shown.</summary>
public sealed record TestResult(string Duty, Milestones Reached, int Stuck, int Deaths, TimeSpan Time, string End)
{
    private static readonly (Milestones Part, string Name)[] Parts =
    [
        (Milestones.Queued, "Queue"), (Milestones.Entered, "Entrance"), (Milestones.Walked, "Walking"), (Milestones.Fought, "Fighting"),
        (Milestones.FoughtBoss, "Bosses"), (Milestones.Finished, "Finishing"), (Milestones.Left, "Leaving"),
    ];

    public bool IsGood => this.Reached.HasFlag(Milestones.Finished | Milestones.Left);

    public List<Check> Checks()
    {
        var checks = Parts.Select(x => this.Reached.HasFlag(x.Part)
            ? new Check(x.Name, CheckResult.Good, "Works")
            : new Check(x.Name, CheckResult.Bad, "Didn't get there")).ToList();
        if (this.Stuck > 0)
            checks.Add(new Check("Way", CheckResult.Warning, $"There was no way on {this.Stuck} times, and another one was tried"));
        if (this.Deaths > 0)
            checks.Add(new Check("Defeats", CheckResult.Warning, this.Deaths.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return checks;
    }
}

/// <summary>Everything as text, to ask for help with. Says nothing about who plays.</summary>
public static class CheckReport
{
    private const int MostLines = 60;

    public static string Write(string version, IEnumerable<Check> checks, TestResult? test, IEnumerable<LogLine> log)
    {
        var text = new StringBuilder($"Tireless Duty {version}\n");
        Add(text, checks);
        if (test is not null)
        {
            text.Append($"\nTest run: {test.Duty}, {test.Time.TotalMinutes:0} min. {(test.IsGood ? "PASSED" : "FAILED")}\n");
            Add(text, test.Checks());
            text.Append($"End: {test.End}\n");
        }

        var lines = log.TakeLast(MostLines).ToList();
        if (lines.Count > 0)
            text.Append("\nLog:\n").AppendJoin('\n', lines).Append('\n');
        return text.ToString();
    }

    private static void Add(StringBuilder text, IEnumerable<Check> checks)
    {
        foreach (var check in checks)
        {
            text.Append(check.Result switch
            {
                CheckResult.Good => "[ok]   ",
                CheckResult.Warning => "[warn] ",
                _ => "[FAIL] ",
            }).Append(check.Topic).Append(": ").Append(check.Text).Append('\n');
        }
    }
}

public static class TestRun
{
    /// <summary>So far below the player that a mistake doesn't end it.</summary>
    private const int Margin = 10;

    /// <summary>An easy dungeon with NPCs, or null when there is none.</summary>
    public static DutyInfo? Choose(IEnumerable<DutyInfo> duties, int level, int itemLevel, Func<DutyInfo, bool> canPlay)
    {
        var able = duties.Where(x => x.Kind == DutyKind.Dungeon && x.HasSupport && x.RequiredLevel <= level && x.RequiredItemLevel <= itemLevel && canPlay(x)).ToList();
        return able.Where(x => x.RequiredLevel <= level - Margin).OrderByDescending(x => x.RequiredLevel).ThenBy(x => x.Order).FirstOrDefault() ??
               able.OrderBy(x => x.RequiredLevel).ThenBy(x => x.Order).FirstOrDefault();
    }
}
