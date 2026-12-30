namespace TirelessDuty.Core;

/// <summary>An item in the bag.</summary>
/// <param name="Index">Its place there.</param>
public sealed record CrucibleSlot(int Index, uint Item, bool IsUsable);

/// <summary>What matters for the use of an item.</summary>
public sealed record CrucibleMoment
{
    /// <summary>From 0 to 100.</summary>
    public float Health { get; init; } = 100;

    /// <summary>False on the board itself.</summary>
    public bool IsInArena { get; init; }

    public bool InCombat { get; init; }

    /// <summary>Whether the way leads through a camp before the next fight.</summary>
    public bool CampAhead { get; init; }

    /// <summary>Whether enemies stand close enough together for a fang.</summary>
    public bool SeesCrowd { get; init; }

    public IReadOnlyCollection<uint> Statuses { get; init; } = [];
}

/// <summary>Decides when an item is used.</summary>
/// <param name="healInFights">In percent.</param>
/// <param name="healOnBoard">In percent.</param>
/// <param name="blocked">What the player doesn't want to use.</param>
public sealed class CrucibleCare(float healInFights, float healOnBoard, IReadOnlyCollection<uint> blocked)
{
    /// <summary>Enemies within this distance of the target are hit by a fang too.</summary>
    public const float CrowdRadius = 11;

    /// <summary>So many enemies make a fang worth it.</summary>
    public const int Crowd = 4;

    public CrucibleSlot? Choose(IReadOnlyList<CrucibleSlot> bag, CrucibleMoment moment)
    {
        if (this.NeedsHealing(moment))
        {
            var healing = moment.IsInArena ? CrucibleGoods.Healing.Prepend(CrucibleGoods.PotionKit).Concat(CrucibleGoods.LastResorts) : CrucibleGoods.Healing;
            if (this.First(bag, healing) is { } heals)
                return heals;
        }

        var boosts = CrucibleGoods.Boosts.Where(x => !moment.Statuses.Contains(x.Status) && (!x.OnlyInFights || moment.InCombat)).Select(x => x.Item);
        return this.First(bag, boosts) ??
               (moment is { IsInArena: true, InCombat: true, SeesCrowd: true } ? this.First(bag, CrucibleGoods.Damage) : null);
    }

    private bool NeedsHealing(CrucibleMoment moment) => moment.IsInArena
        ? moment.InCombat && moment.Health <= healInFights
        : !moment.CampAhead && moment.Health <= healOnBoard;

    private CrucibleSlot? First(IReadOnlyList<CrucibleSlot> bag, IEnumerable<uint> items) =>
        items.Where(x => !blocked.Contains(x)).Select(x => bag.FirstOrDefault(y => y.Item == x && y.IsUsable)).FirstOrDefault(x => x is not null);
}
