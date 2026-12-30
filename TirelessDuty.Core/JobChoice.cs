namespace TirelessDuty.Core;

/// <summary>A gearset to play with, and the level of its job.</summary>
public sealed record JobSet(int Gearset, uint Job, int Level, int ItemLevel);

public enum JobOrder
{
    /// <summary>All jobs grow together.</summary>
    LowestFirst,

    /// <summary>One job after the other, starting with the one that is closest to the end.</summary>
    HighestFirst,
}

/// <summary>Whom the Duty Finder rewards with a bonus at the moment.</summary>
public enum RoleNeed
{
    Unknown,
    Nobody,
    Tank,
    Healer,
    Damage,
}

/// <summary>Finds the gearset that is right for what comes next.</summary>
public static class JobChoice
{
    /// <param name="sets">All gearsets of the player.</param>
    /// <param name="until">The level that every job should reach.</param>
    /// <param name="worn">The number of the gearset that is worn. Among equals it stays.</param>
    public static JobSet? ForLeveling(IEnumerable<JobSet> sets, int until, JobOrder order, int worn)
    {
        var candidates = sets.Where(x => x.Level >= Leveling.FirstLevel && x.Level < until && IsUsable(x));
        var ordered = order == JobOrder.LowestFirst ? candidates.OrderBy(x => x.Level) : candidates.OrderByDescending(x => x.Level);
        return ordered.ThenByDescending(x => x.Gearset == worn).ThenByDescending(x => x.ItemLevel).ThenBy(x => x.Gearset).FirstOrDefault();
    }

    /// <summary>What is worn stays when it has the role already. Null when nothing fits.</summary>
    public static JobSet? ForRole(IEnumerable<JobSet> sets, RoleNeed need, int level, int itemLevel, int worn) => sets
        .Where(x => NeedOf(JobGroups.RoleOf(x.Job)) == need && IsUsable(x) && x.Level >= level && x.ItemLevel >= itemLevel)
        .OrderByDescending(x => x.Gearset == worn).ThenByDescending(x => x.ItemLevel).ThenByDescending(x => x.Level).ThenBy(x => x.Gearset)
        .FirstOrDefault();

    /// <summary>Reads the list that the Duty Finder keeps, with a number for each kind of roulette.</summary>
    public static RoleNeed ReadNeed(ReadOnlySpan<byte> needs, int kind)
    {
        // Before the game has filled it there are only zeros, which would mean a tank everywhere.
        if (kind <= 0 || kind >= needs.Length || needs.IndexOfAnyExcept((byte)0) < 0)
            return RoleNeed.Unknown;
        return needs[kind] switch
        {
            0 => RoleNeed.Tank,
            1 => RoleNeed.Healer,
            2 => RoleNeed.Damage,
            3 => RoleNeed.Nobody,
            _ => RoleNeed.Unknown,
        };
    }

    private static RoleNeed NeedOf(JobRole role) => role switch
    {
        JobRole.Tank => RoleNeed.Tank,
        JobRole.Healer => RoleNeed.Healer,
        JobRole.Melee or JobRole.Ranged => RoleNeed.Damage,
        _ => RoleNeed.Unknown,
    };

    private static bool IsUsable(JobSet set) => JobGroups.RoleOf(set.Job) != JobRole.None && !JobGroups.IsLimited(set.Job);
}
