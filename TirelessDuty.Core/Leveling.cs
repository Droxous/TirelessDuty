namespace TirelessDuty.Core;

/// <summary>Finds the duty that is worth the most at a level.</summary>
public static class Leveling
{
    public const int FirstLevel = 15;
    public const int FirstTrustLevel = 71;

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
}
