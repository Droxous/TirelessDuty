namespace TirelessDuty.Core;

/// <summary>How long the queue took at one time of the day.</summary>
/// <param name="From">The hour it begins with, by the clock of the player.</param>
public sealed record WaitTime(JobRole Role, int From, TimeSpan Average, int Runs)
{
    public int To => (this.From + WaitTimes.Hours) % 24;
}

/// <summary>What the own runs say about the queue.</summary>
public static class WaitTimes
{
    /// <summary>The length of one part of the day.</summary>
    public const int Hours = 3;

    /// <summary>With fewer it is only luck.</summary>
    private const int Enough = 3;

    /// <summary>Healers wait as long as each other, and so do all kinds of damage dealers.</summary>
    private static JobRole Kind(JobRole role) => role == JobRole.Ranged ? JobRole.Melee : role;

    /// <summary>The shortest first.</summary>
    /// <param name="zone">Where the player lives.</param>
    public static List<WaitTime> Of(IEnumerable<RunRecord> history, bool isRoulette, uint id, TimeZoneInfo zone) =>
    [
        .. history.Where(x => x.Mode == EntryMode.Matched && x.Waited > 0 && (isRoulette ? x.Roulette == id : x.Roulette == 0 && x.Duty == id))
            .GroupBy(x => (Kind(JobGroups.RoleOf(x.Job)), TimeZoneInfo.ConvertTimeFromUtc(QueuedAt(x), zone).Hour / Hours * Hours))
            .Where(x => x.Count() >= Enough)
            .Select(x => new WaitTime(x.Key.Item1, x.Key.Item2, TimeSpan.FromSeconds(x.Average(y => y.Waited)), x.Count()))
            .OrderBy(x => x.Average),
    ];

    /// <summary>What to expect with a role at this moment, or null when there were too few runs.</summary>
    public static WaitTime? Now(IEnumerable<WaitTime> times, JobRole role, DateTime local) =>
        times.FirstOrDefault(x => x.Role == Kind(role) && x.From == local.Hour / Hours * Hours);

    private static DateTime QueuedAt(RunRecord run) => DateTime.SpecifyKind(run.At, DateTimeKind.Utc).AddSeconds(-run.Seconds - run.Waited);
}
