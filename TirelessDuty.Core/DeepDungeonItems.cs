namespace TirelessDuty.Core;

/// <summary>The pomanders, by their rows in the game's list. The protomanders of Eureka Orthos have rows of their own there.</summary>
public enum Pomander : byte
{
    None,
    Safety,
    Sight,
    Strength,
    Steel,
    Affluence,
    Flight,
    Alteration,
    Purity,
    Fortune,
    Witching,
    Serenity,
    Rage,
    Lust,
    Intuition,
    Raising,
    Resolution,
    Frailty,
    Concealment,
    Petrification,
    Lethargy,
    Storms,
    Dread,
    Haste = 36,
    Purification,
    Devotion,
}

/// <param name="Index">Its place in the window.</param>
/// <param name="IsActive">Its effect is there already.</param>
public sealed record PomanderSlot(int Index, Pomander Item, int Count, bool IsUsable, bool IsActive);

/// <summary>What matters for the use of a pomander.</summary>
public sealed record PomanderMoment(DeepDungeon Dungeon, int Floor)
{
    /// <summary>From 0 to 100.</summary>
    public float Health { get; init; } = 100;

    public bool InCombat { get; init; }

    /// <summary>Enemies that fight the party.</summary>
    public int Attackers { get; init; }

    public bool IsPassageOpen { get; init; }

    public bool IsReturnOpen { get; init; }

    public bool SomebodyIsDead { get; init; }

    public bool HasPox { get; init; }

    /// <summary>The floor doesn't let anyone recover.</summary>
    public bool CantRecover { get; init; }

    /// <summary>The map shows more than one passage, and only one is real.</summary>
    public bool SeesFalsePassage { get; init; }
}

/// <summary>Decides when a pomander is used.</summary>
/// <param name="opensChests">Whether more chests are of any use.</param>
public sealed class PomanderRules(bool opensChests)
{
    /// <summary>Nobody can carry more of a kind, so another one would be lost.</summary>
    public const int Most = 3;

    /// <summary>So many attackers are too many for one who is hurt.</summary>
    private const int Crowd = 3;

    private const float InDanger = 50;

    private const byte FirstProtomander = 23;
    private const byte ProtoIntuition = 34;
    private const byte ProtoRaising = 35;

    /// <summary>Kept for the bosses, as long as there is room for more.</summary>
    private static readonly Pomander[] ForBosses = [Pomander.Strength, Pomander.Steel, Pomander.Haste];

    /// <summary>
    /// Used when the next one would be lost. Not here: what brings mimics, and what turns the player into something that no rotation
    /// can play.
    /// </summary>
    private static readonly Pomander[] WhenFull =
    [
        Pomander.Strength, Pomander.Steel, Pomander.Haste, Pomander.Fortune, Pomander.Intuition, Pomander.Frailty, Pomander.Petrification,
        Pomander.Lethargy, Pomander.Storms, Pomander.Concealment,
    ];

    public static Pomander FromRow(byte row) => row switch
    {
        ProtoIntuition => Pomander.Intuition,
        ProtoRaising => Pomander.Raising,
        >= FirstProtomander and < ProtoIntuition => (Pomander)(row - FirstProtomander + 1),
        _ => Enum.IsDefined((Pomander)row) ? (Pomander)row : Pomander.None,
    };

    public PomanderSlot? Choose(IReadOnlyList<PomanderSlot> bag, PomanderMoment moment)
    {
        if (moment is { SomebodyIsDead: true, IsReturnOpen: false } && First(bag, Pomander.Raising) is { } raising)
            return raising;

        var isBossFloor = moment.Dungeon.IsBossFloor(moment.Floor);
        if (moment.InCombat)
            return !isBossFloor && moment.Attackers >= Crowd && moment.Health < InDanger ? First(bag, Pomander.Witching) : null;
        if (moment.HasPox && First(bag, Pomander.Purity, Pomander.Purification) is { } cure)
            return cure;
        if (moment.CantRecover && First(bag, Pomander.Serenity) is { } serenity)
            return serenity;
        if (isBossFloor)
            return First(bag, ForBosses);
        if (moment.Floor == moment.Dungeon.LastFloor)
            return null;
        if (moment.SeesFalsePassage && First(bag, Pomander.Safety) is { } safety)
            return safety;

        // In the second half traps and detours can cost the whole save.
        var isDeep = moment.Floor * 2 > moment.Dungeon.LastFloor;
        // At the end of a floor most of them would do nothing anymore.
        return (moment.IsPassageOpen ? null : First(bag, isDeep ? 1 : Most, Pomander.Safety, Pomander.Sight)) ??
               this.ForNextFloor(bag, moment, isDeep) ??
               (moment.IsPassageOpen ? null : First(bag, Most, WhenFull));
    }

    private PomanderSlot? ForNextFloor(IReadOnlyList<PomanderSlot> bag, PomanderMoment moment, bool isDeep)
    {
        var next = moment.Floor + 1;
        if (moment.Dungeon.IsBossFloor(next) || next >= moment.Dungeon.LastFloor)
            return null;
        return First(bag, opensChests ? 1 : Most, Pomander.Affluence) ?? First(bag, isDeep ? 1 : Most, Pomander.Flight) ?? First(bag, Most, Pomander.Devotion);
    }

    private static PomanderSlot? First(IReadOnlyList<PomanderSlot> bag, params Pomander[] items) => First(bag, 1, items);

    /// <param name="least">How many of a kind there have to be.</param>
    private static PomanderSlot? First(IReadOnlyList<PomanderSlot> bag, int least, params Pomander[] items) =>
        items.Select(x => bag.FirstOrDefault(y => y.Item == x && y.Count >= least && y is { IsUsable: true, IsActive: false })).FirstOrDefault(x => x is not null);
}
