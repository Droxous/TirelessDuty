namespace TirelessDuty.Core;

/// <summary>A piece of gear in the bags or the armoury chest, with everything that speaks for keeping it.</summary>
public sealed record GearPiece
{
    public uint ItemId { get; init; }

    public bool IsHq { get; init; }

    public int ItemLevel { get; init; }

    /// <summary>1 is white, 2 green, 3 blue, 4 purple, 7 pink.</summary>
    public int Rarity { get; init; }

    public bool IsInGearset { get; init; }

    /// <summary>Better than what one of the gearsets has in its place.</summary>
    public bool IsUpgrade { get; init; }

    public bool HasMateria { get; init; }

    /// <summary>Dyed, glamoured or with a crest.</summary>
    public bool IsPersonal { get; init; }

    /// <summary>The armoire takes it, so it isn't easy to get back, or it is a goal of the player.</summary>
    public bool IsKeepsake { get; init; }

    /// <summary>It gives materia now.</summary>
    public bool IsBonded { get; init; }

    /// <summary>What the crafter who can take it apart has. Zero when nobody can.</summary>
    public float DesynthSkill { get; init; }

    /// <summary>What the Grand Company pays. Zero when it doesn't want it.</summary>
    public int Seals { get; init; }
}

public sealed class DesynthRules
{
    public bool NormalOnly { get; set; }

    /// <summary>Only what still raises the skill.</summary>
    public bool OnlyForSkill { get; set; }

    /// <summary>How far above the item the skill may be.</summary>
    public int SkillAbove { get; set; } = 50;
}

public static class GearRules
{
    /// <summary>Whether it may be given away at all. When in doubt it stays.</summary>
    public static bool IsSpare(GearPiece piece) =>
        piece is { IsInGearset: false, IsUpgrade: false, HasMateria: false, IsPersonal: false, IsKeepsake: false, IsBonded: false };

    /// <param name="highest">The highest skill that anyone can reach now.</param>
    public static bool ShouldDesynth(GearPiece piece, DesynthRules rules, float highest) =>
        IsSpare(piece) && piece.DesynthSkill > 0 && !(rules.NormalOnly && piece.IsHq) &&
        (!rules.OnlyForSkill || piece.DesynthSkill < Math.Min(piece.ItemLevel + rules.SkillAbove, highest));

    /// <summary>The Grand Company picks the copy itself, so all copies have to be spare.</summary>
    public static bool ShouldDeliver(GearPiece piece, IEnumerable<GearPiece> all) =>
        piece.Seals > 0 && all.Where(x => x.ItemId == piece.ItemId).All(IsSpare);

    /// <param name="slots">Where the item can be worn.</param>
    /// <param name="worn">The item levels of a gearset that can wear it, by slot. Zero is an empty slot.</param>
    public static bool IsUpgrade(int itemLevel, IEnumerable<int> slots, IReadOnlyList<int> worn) =>
        slots.Any(x => x < worn.Count && itemLevel > worn[x]);
}
