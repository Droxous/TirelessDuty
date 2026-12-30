namespace TirelessDuty.Core;

/// <summary>What the character can do outside of duties. Stored by name, so the order doesn't matter.</summary>
public enum ChoreKind
{
    Coffers,
    Gear,
    Repair,
    Materia,
    Desynth,
    UseCards,
    SellCards,
    Armoire,
    Dresser,
    Deliver,
    Shop,
    Retainers,
    OtherCharacters,
    Discard,
    Commands,
    Wait,
    Home,

    /// <summary>The last one, so that its time isn't spent on the others.</summary>
    Eat,

    /// <summary>Lets Artisan work on a list.</summary>
    Craft,

    /// <summary>Lets JunkAway sell at a vendor.</summary>
    SellJunk,
}

[Flags]
public enum ChoreTime
{
    Never = 0,

    /// <summary>Once, before the first duty.</summary>
    Before = 1,

    /// <summary>After a duty, when another one follows.</summary>
    Between = 2,

    /// <summary>Once, when nothing follows anymore.</summary>
    After = 4,

    /// <summary>In the queue for a duty with other players. Only some can be done there.</summary>
    Waiting = 8,
}

public sealed class ChoreSetting
{
    public ChoreKind Kind { get; set; }

    public ChoreTime Times { get; set; }

    /// <summary>Between duties only once every this many of them.</summary>
    public int Every { get; set; } = 1;

    /// <summary>Only with fewer free slots in the bags than this. Zero is for always.</summary>
    public int SlotsBelow { get; set; }
}

/// <summary>The player's list, which also is the order.</summary>
public static class ChoreList
{
    /// <summary>With more room than this the way to a vendor isn't worth it.</summary>
    private const int WorthSelling = 25;

    private static readonly ChoreKind[] FromTheStart = [ChoreKind.Repair, ChoreKind.Commands];

    /// <summary>Adds what a new version brought along, and drops what is there twice.</summary>
    public static void Complete(List<ChoreSetting> list)
    {
        var known = new HashSet<ChoreKind>();
        list.RemoveAll(x => !Enum.IsDefined(x.Kind) || !known.Add(x.Kind));
        foreach (var kind in Enum.GetValues<ChoreKind>().Where(x => !known.Contains(x)))
            list.Add(new ChoreSetting { Kind = kind, Times = FromTheStart.Contains(kind) ? ChoreTime.Before | ChoreTime.Between : ChoreTime.Never, SlotsBelow = kind == ChoreKind.SellJunk ? WorthSelling : 0 });
    }

    /// <param name="runs">How many duties are over.</param>
    /// <param name="freeSlots">In the bags.</param>
    public static IReadOnlyList<ChoreKind> Due(IEnumerable<ChoreSetting> list, ChoreTime time, int runs, int freeSlots) =>
    [
        .. list.Where(x => (x.Times & time) != 0 && (time != ChoreTime.Between || runs % Math.Max(x.Every, 1) == 0) && (x.SlotsBelow <= 0 || freeSlots < x.SlotsBelow)).Select(x => x.Kind),
    ];
}
