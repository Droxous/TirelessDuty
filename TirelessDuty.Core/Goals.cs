namespace TirelessDuty.Core;

/// <summary>When the game gives everything back.</summary>
public static class Resets
{
    private const int DailyHour = 15;
    private const int WeeklyHour = 8;

    public static DateTime NextDaily(DateTime now) => Next(now, now.Date.AddHours(DailyHour), 1);

    /// <summary>On Tuesdays.</summary>
    public static DateTime NextWeekly(DateTime now) => Next(now, now.Date.AddDays(((int)DayOfWeek.Tuesday - (int)now.DayOfWeek + 7) % 7).AddHours(WeeklyHour), 7);

    private static DateTime Next(DateTime now, DateTime reset, int days) => reset > now ? reset : reset.AddDays(days);
}

/// <summary>What earlier runs say about reaching something.</summary>
public static class GoalForecast
{
    /// <summary>The experience of a duty changes with the level, so only runs close to it count when there are any.</summary>
    private const int Near = 5;

    /// <summary>How long a job takes, or null when nothing is known yet.</summary>
    /// <param name="have">The experience within the level.</param>
    /// <param name="toNext">What each level needs.</param>
    public static TimeSpan? Level(int level, long have, int until, Func<int, long> toNext, IReadOnlyList<RunRecord> history)
    {
        var useful = history.Where(x => x.Experience > 0 && x.Seconds > 0).ToList();
        if (useful.Count == 0)
            return null;
        var hours = 0.0;
        for (var at = level; at < until; at++)
        {
            var near = useful.Where(x => Math.Abs(x.Level - at) <= Near).ToList();
            if (near.Count == 0)
            {
                var closest = useful.Min(x => Math.Abs(x.Level - at));
                near = useful.Where(x => Math.Abs(x.Level - at) == closest).ToList();
            }

            var rate = near.Sum(x => x.Experience) / near.Sum(x => (x.Seconds + x.Waited) / 3600.0);
            hours += Math.Max(toNext(at) - (at == level ? have : 0), 0) / rate;
        }

        return TimeSpan.FromHours(hours);
    }

    /// <summary>How long this week's tomestones take in the duty that gives them the fastest.</summary>
    public static TimeSpan? Tomestones(int missing, IReadOnlyList<RunRecord> history)
    {
        if (missing <= 0)
            return TimeSpan.Zero;
        var best = history.Where(x => x is { Success: true, Tomestones: > 0 }).GroupBy(x => x.Duty)
            .Select(x => (Runs: x.Average(y => (double)y.Tomestones!.Value), Time: x.Average(y => (double)y.Seconds + y.Waited)))
            .OrderByDescending(x => x.Runs / Math.Max(x.Time, 1)).Select(x => ((double, double)?)x).FirstOrDefault();
        return best is not var (each, seconds) ? null : TimeSpan.FromSeconds(Math.Ceiling(missing / each) * seconds);
    }

    /// <summary>How often an item was found in a duty, and in how many runs.</summary>
    public static (int Found, int Runs) Chance(uint duty, uint item, Memory memory, IReadOnlyList<RunRecord> history) =>
        (memory.Drops.GetValueOrDefault(duty)?.GetValueOrDefault(item) ?? 0, history.Count(x => x.Success && x.Duty == duty));
}

/// <summary>Finds the duty for the tomestones that are limited each week.</summary>
public static class TomestoneSource
{
    /// <summary>
    /// The game doesn't say which duty gives them. The newest ones at the highest level do, and after the first run it is known.
    /// </summary>
    public static DutyInfo? Choose(IEnumerable<DutyInfo> duties, int level, int itemLevel, Func<DutyInfo, bool> canPlay, IReadOnlyList<RunRecord> history)
    {
        var able = duties.Where(x => x.Kind == DutyKind.Dungeon && x.HasSupport && x.RequiredLevel == level && x.RequiredItemLevel <= itemLevel && canPlay(x))
            .OrderByDescending(x => x.RequiredItemLevel).ThenByDescending(x => x.Order).ToList();
        var known = history.Where(x => x is { Success: true, Tomestones: not null }).ToLookup(x => x.Duty);
        return able.Where(x => known[x.Id].Any(y => y.Tomestones > 0))
                   .MaxBy(x => known[x.Id].Sum(y => (double)y.Tomestones!.Value) / Math.Max(known[x.Id].Sum(y => (double)y.Seconds), 1)) ??
               able.FirstOrDefault(x => !known[x.Id].Any());
    }
}
