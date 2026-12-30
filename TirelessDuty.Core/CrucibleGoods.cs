using System.Globalization;

namespace TirelessDuty.Core;

public enum CrucibleKind
{
    Unknown,
    Healing,
    Boost,
    Gear,
    Damage,
    Feed,
    Other,
}

/// <param name="Value">What the shop pays for it, which tells how good the game thinks it is.</param>
public sealed record CrucibleItem(uint Id, string Name, CrucibleKind Kind, int Value);

/// <summary>What the game's sheet of Crucible items doesn't tell.</summary>
public static class CrucibleGoods
{
    private const int GearType = 1;
    private const int ItemType = 2;
    private const int FeedType = 3;

    /// <summary>Potions and ashes, the strongest first. They can be used anywhere.</summary>
    public static readonly uint[] Healing = [79, 78, 77, 76, 82, 81, 80];

    /// <summary>The potion kit only works in a fight.</summary>
    public const uint PotionKit = 140;

    /// <summary>What helps to survive a fight when nothing is left that heals.</summary>
    public static readonly uint[] LastResorts = [112, 102, 137, 135];

    /// <summary>Fangs that hit everyone around the target.</summary>
    public static readonly uint[] Damage = [128, 129, 130, 131, 132, 133, 134];

    /// <summary>What leaves an effect on the player, so that a second one would be wasted.</summary>
    public static readonly (uint Item, uint Status, bool OnlyInFights)[] Boosts =
        [(138, 4870, false), (99, 4846, false), (98, 4846, false), (101, 4856, true), (100, 4855, true)];

    /// <summary>Only one of these axes counts.</summary>
    private static readonly uint[] ElementalAxes = [38, 39, 40, 41, 42, 43];

    /// <summary>Gear that does nothing without another piece.</summary>
    private static readonly Dictionary<uint, uint> Needs = new() { [71] = 29, [61] = 34 };

    /// <param name="type">What the game's sheet says.</param>
    public static CrucibleKind KindOf(uint item, int type) => type switch
    {
        GearType => CrucibleKind.Gear,
        FeedType => CrucibleKind.Feed,
        ItemType when item == PotionKit || Healing.Contains(item) => CrucibleKind.Healing,
        ItemType when Damage.Contains(item) => CrucibleKind.Damage,
        ItemType when Boosts.Any(x => x.Item == item) => CrucibleKind.Boost,
        ItemType => CrucibleKind.Other,
        _ => CrucibleKind.Unknown,
    };

    /// <summary>Whether a piece of gear would do nothing next to what the player has.</summary>
    public static bool IsWasted(uint gear, IReadOnlyCollection<uint> owned, bool looksForNeeds) =>
        owned.Contains(gear) ||
        ElementalAxes.Contains(gear) && owned.Any(ElementalAxes.Contains) ||
        looksForNeeds && Needs.TryGetValue(gear, out var need) && !owned.Contains(need);

    /// <summary>The first number in a text such as "1,234" or "Rank 12". Zero when there is none.</summary>
    public static int Number(string text)
    {
        var start = text.AsSpan().IndexOfAnyInRange('0', '9');
        if (start < 0)
            return 0;

        var digits = "";
        for (var i = start; i < text.Length; i++)
        {
            if (char.IsAsciiDigit(text[i]))
                digits += text[i];
            else if (!IsSeparator(text, i))
                break;
        }

        return int.TryParse(digits, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    /// <summary>Every language separates thousands in its own way, but always in front of three digits.</summary>
    private static bool IsSeparator(string text, int at) =>
        text[at] is ',' or '.' or '\'' or ' ' or '\u00A0' or '\u202F' && at + 3 < text.Length && text.AsSpan(at + 1, 3).IndexOfAnyExceptInRange('0', '9') < 0 &&
        (at + 4 == text.Length || !char.IsAsciiDigit(text[at + 4]));
}
