namespace TirelessDuty.Core;

/// <summary>How long a list will take, from how long the same duties took before.</summary>
/// <param name="Unknown">Runs that nothing is known about.</param>
/// <param name="IsOpen">Whether something on the list ends with a level, which can't be told ahead.</param>
public sealed record Forecast(TimeSpan Time, int Unknown, bool IsOpen)
{
    /// <summary>Only the latest ones count, since the gear gets better.</summary>
    private const int Latest = 10;

    /// <param name="left">What is still to do, and how often.</param>
    /// <param name="history">The latest last.</param>
    public static Forecast Of(IEnumerable<(PlanEntry Entry, int Runs)> left, IReadOnlyList<RunRecord> history)
    {
        var time = TimeSpan.Zero;
        var unknown = 0;
        var isOpen = false;
        foreach (var (entry, runs) in left.Where(x => x.Runs > 0))
        {
            if (entry.EndsWithLevel)
                isOpen = true;
            else if (Usual(entry, history) is { } usual)
                time += usual * runs;
            else
                unknown += runs;
        }

        return new Forecast(time, unknown, isOpen);
    }

    /// <summary>With the wait before it.</summary>
    private static TimeSpan? Usual(PlanEntry entry, IReadOnlyList<RunRecord> history)
    {
        if (entry.IsLeveling)
            return null;
        var same = history.Reverse().Where(x => x.Success && x.Mode == entry.Mode && (entry.IsRoulette ? x.Roulette == entry.Id : x.Roulette == 0 && x.Duty == entry.Id)).Take(Latest).ToList();
        return same.Count == 0 ? null : TimeSpan.FromSeconds(same.Average(x => x.Seconds + x.Waited));
    }
}
