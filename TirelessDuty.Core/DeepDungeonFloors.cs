namespace TirelessDuty.Core;

/// <summary>A dungeon whose floors are different every time.</summary>
/// <param name="Id">The game's own number for it.</param>
/// <param name="Word">What someone types for it.</param>
/// <param name="Duties">One duty for every ten floors, from the first floor on.</param>
/// <param name="Starts">The floors on which a new save can begin.</param>
/// <param name="LateBoss">The last boss waits one floor earlier than the others, right before the last floor.</param>
public sealed record DeepDungeon(int Id, string Word, IReadOnlyList<uint> Duties, IReadOnlyList<int> Starts, bool LateBoss)
{
    public const int SetSize = 10;

    public int LastFloor => this.Duties.Count * SetSize;

    /// <summary>The last floor has no fight, only a way out.</summary>
    public bool IsBossFloor(int floor) => floor < this.LastFloor && (floor % SetSize == 0 || this.LateBoss && floor == this.LastFloor - 1);

    public DeepDungeonSet SetOf(int floor) => new(this, ((Math.Clamp(floor, 1, this.LastFloor) - 1) / SetSize * SetSize) + 1);
}

/// <summary>Ten floors, which the game plays as one duty.</summary>
public sealed record DeepDungeonSet(DeepDungeon Dungeon, int First)
{
    public int Last => this.First + DeepDungeon.SetSize - 1;

    public uint Duty => this.Dungeon.Duties[(this.First - 1) / DeepDungeon.SetSize];

    public bool IsLast => this.Last == this.Dungeon.LastFloor;
}

/// <summary>The deep dungeons of the game, and how an entry of the list goes through their floors.</summary>
public static class DeepDungeonFloors
{
    public static readonly IReadOnlyList<DeepDungeon> All =
    [
        new(1, "palace", [.. Numbers(174, 5), .. Numbers(204, 15)], [1, 51], false),
        new(2, "heaven", [.. Numbers(540, 10)], [1, 21], false),
        new(3, "orthos", [.. Numbers(897, 10)], [1, 21], true),
        new(4, "pilgrim", [.. Numbers(1032, 10)], [1, 21, 31, 51, 71], true),
    ];

    private static readonly Dictionary<uint, DeepDungeonSet> Sets =
        All.SelectMany(x => x.Duties.Select((_, i) => x.SetOf((i * DeepDungeon.SetSize) + 1))).ToDictionary(x => x.Duty);

    public static DeepDungeonSet? Find(uint duty) => Sets.GetValueOrDefault(duty);

    /// <summary>The floors an entry goes through, in whole sets. Null when it isn't for a deep dungeon.</summary>
    public static (DeepDungeonSet From, DeepDungeonSet To)? RangeOf(PlanEntry entry)
    {
        if (entry.IsRoulette || entry.IsLeveling || Find(entry.Id) is not { } from)
            return null;
        return (from, from.Dungeon.SetOf(Math.Max(entry.LastFloor, from.Last)));
    }

    /// <summary>Whether an entry is through once this duty is done. Everything but a deep dungeon is.</summary>
    public static bool IsWhole(PlanEntry entry, uint done) =>
        RangeOf(entry) is not { } range || Find(done) is not { } set || set.Dungeon != range.To.Dungeon || set.First >= range.To.First;

    /// <summary>Compares the floors that a save leads to with what was asked for. Null when it fits.</summary>
    public static string? FindProblem(PlanEntry entry, uint duty)
    {
        if (RangeOf(entry) is not { } range)
            return null;
        if (Find(duty) is not { } set || set.Dungeon != range.From.Dungeon)
            return "Another duty came up than the one that was asked for, so it wasn't accepted.";
        return set.First >= range.From.First && set.First <= range.To.First ? null :
            $"This save leads to floors {set.First} to {set.Last}, but the list asks for {range.From.First} to {range.To.Last}. Choose the other save, or reset this one.";
    }

    /// <summary>Whether a save that went through these floors has to start over before it fits an entry.</summary>
    /// <param name="done">The last floors that were done with it.</param>
    public static bool HasToStartOver(PlanEntry entry, DeepDungeonSet done) => RangeOf(entry) is { } range && range.From.Dungeon == done.Dungeon &&
        (done.IsLast || done.Last + 1 > range.To.First || done.Last + 1 < range.From.First);

    private static IEnumerable<uint> Numbers(uint first, uint count)
    {
        for (var i = 0u; i < count; i++)
            yield return first + i;
    }
}
