namespace TirelessDuty.Core;

/// <summary>Finds the duty that is worth the most at a level.</summary>
public static class Leveling
{
    public const int FirstLevel = 15;
    public const int FirstTrustLevel = 71;

    private const int SimilarLevels = 3;
    private const int EnoughRuns = 2;

    /// <summary>Castrum Meridianum, the only one at the end of an expansion that is worth it.</summary>
    private const uint CastrumMeridianum = 1043;

    /// <param name="level">Of the character, or of the lowest one in the party.</param>
    /// <param name="duties">All of them.</param>
    /// <param name="canPlay">Whether it is unlocked and has a path.</param>
    public static DutyInfo? Choose(IEnumerable<DutyInfo> duties, EntryMode mode, int level, int itemLevel, Func<DutyInfo, bool> canPlay) => duties
        .Where(x => x.Kind == DutyKind.Dungeon && (mode == EntryMode.Trust ? x.HasTrust : x.HasSupport))
        .Where(x => x.RequiredLevel >= FirstLevel && x.RequiredLevel <= level && x.RequiredItemLevel <= itemLevel)
        // Those at the end of an expansion are made for gear, and give little experience.
        .Where(x => x.RequiredLevel % 10 != 0 || x.TerritoryId == CastrumMeridianum)
        .OrderByDescending(x => x.RequiredLevel).ThenBy(x => x.RequiredItemLevel).ThenBy(x => x.Order)
        .FirstOrDefault(canPlay);

    /// <summary>
    /// The one that gave the most experience per hour so far. The one for the level is played first, until enough is known about it.
    /// </summary>
    public static DutyInfo? ChooseFastest(IReadOnlyCollection<DutyInfo> duties, EntryMode mode, int level, int itemLevel, Func<DutyInfo, bool> canPlay, IReadOnlyList<RunRecord> history)
    {
        if (Choose(duties, mode, level, itemLevel, canPlay) is not { } usual || RateOf(usual) is not { } best)
            return Choose(duties, mode, level, itemLevel, canPlay);
        var fastest = usual;
        foreach (var duty in duties.Where(x => x.Id != usual.Id && x.Kind == DutyKind.Dungeon && (mode == EntryMode.Trust ? x.HasTrust : x.HasSupport) &&
                                               x.RequiredLevel <= level && x.RequiredItemLevel <= itemLevel))
        {
            if (RateOf(duty) is not { } rate || rate <= best || !canPlay(duty))
                continue;
            (fastest, best) = (duty, rate);
        }

        return fastest;

        // Failed runs count as well, since they took their time.
        double? RateOf(DutyInfo duty)
        {
            var runs = history.Where(x => x.Duty == duty.Id && x.Mode == mode && Math.Abs(x.Level - level) <= SimilarLevels).ToList();
            return runs.Count < EnoughRuns ? null : runs.Sum(x => (double)x.Experience) / Math.Max(runs.Sum(x => (double)x.Seconds), 1);
        }
    }
}
