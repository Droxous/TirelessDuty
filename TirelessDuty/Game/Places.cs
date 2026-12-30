using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using TirelessDuty.DeepDungeons;

namespace TirelessDuty.Game;

/// <summary>What belongs to one of the three Grand Companies.</summary>
/// <param name="Officer">Takes gear for seals.</param>
/// <param name="Inn">The room itself, which is a place of its own.</param>
internal sealed record Company(
    uint City,
    uint Ticket,
    (uint Id, Vector3 At) Officer,
    (uint Id, Vector3 At) Innkeeper,
    uint Inn,
    uint InnDoor,
    (uint Id, Vector3 At) BarracksDoor,
    uint Barracks,
    uint BarracksExit,
    uint Sergeant,
    uint InnMender);

/// <summary>Fixed places of the game.</summary>
internal static unsafe class Places
{
    /// <summary>In the order the game gives the companies.</summary>
    private static readonly Company[] Companies =
    [
        new(128, 21069, (1002388, new Vector3(94.02f, 40.28f, 74.48f)), (1000974, new Vector3(15.43f, 40f, 12.47f)), 177, 2001010,
            (2007527, new Vector3(98.01f, 41.28f, 62.79f)), 536, 2007528, 1016924, 1003251),
        new(132, 21070, (1002394, new Vector3(-68.68f, -0.5f, -8.47f)), (1000102, new Vector3(25.66f, -8f, 99.74f)), 179, 2000087,
            (2006962, new Vector3(-80.22f, 0.47f, -7f)), 534, 2006963, 1016986, 1000394),
        new(130, 21071, (1002391, new Vector3(-142.83f, 4.1f, -106.31f)), (1001976, new Vector3(28.86f, 7f, -80.13f)), 178, 2001011,
            (2007529, new Vector3(-153.31f, 5.23f, -98.04f)), 535, 2007530, 1016987, 1004416),
    ];

    /// <summary>Summoning bells that everyone can use, by territory.</summary>
    public static readonly IReadOnlyDictionary<uint, (string Name, uint Id, Vector3 At)> Bells = new Dictionary<uint, (string, uint, Vector3)>
    {
        [129] = ("Limsa Lominsa", 2000401, new Vector3(-123.89f, 17.99f, 21.47f)),
        [133] = ("Gridania", 2000401, new Vector3(171.01f, 15.49f, -101.49f)),
        [131] = ("Ul'dah", 2000401, new Vector3(148.91f, 3.98f, -44.21f)),
        [419] = ("Ishgard", 2000401, new Vector3(-151.17f, -12.65f, -11.76f)),
        [635] = ("Rhalgr's Reach", 2000441, new Vector3(-57.63f, -0.02f, 49.3f)),
        [628] = ("Kugane", 2000441, new Vector3(19.39f, 4.04f, 53.03f)),
        [759] = ("Doman Enclave", 2006565, new Vector3(60.56f, -0.02f, -3.98f)),
        [819] = ("Crystarium", 2010284, new Vector3(-69.84f, -7.71f, 123.49f)),
        [820] = ("Eulmore", 2010284, new Vector3(7.19f, 83.18f, 31.45f)),
        [962] = ("Old Sharlayan", 2000441, new Vector3(42.1f, 2.52f, -39.41f)),
        [963] = ("Radz-at-Han", 2000441, new Vector3(26.75f, -0.02f, -53.7f)),
        [1185] = ("Tuliyollal", 2000441, new Vector3(18.57f, -14.02f, 120.41f)),
        [1186] = ("Solution Nine", 2000441, new Vector3(-151.6f, 0.6f, -15.3f)),
    };

    public const uint InnBell = 2000403;
    public const uint HouseBell = 196630;

    /// <summary>That of the player, or null without one.</summary>
    public static Company? OwnCompany => PlayerState.Instance()->GrandCompany is >= 1 and <= 3 and var number ? Companies[number - 1] : null;

    /// <summary>Everyone may sleep in any city, so without a company it is Limsa Lominsa.</summary>
    public static Company Hosts => OwnCompany ?? Companies[0];

    /// <summary>The door to leave this room by, when the character is in one that has no other way out.</summary>
    public static uint? DoorOut(uint territory)
    {
        foreach (var company in Companies)
        {
            if (company.Inn == territory)
                return company.InnDoor;
            if (company.Barracks == territory)
                return company.BarracksExit;
        }

        return DeepDungeonThings.HallExit();
    }

    public static bool IsInn(uint territory) => Companies.Any(x => x.Inn == territory);

    /// <summary>The player's own house or room, or null.</summary>
    public static HouseId? House(EstateType type)
    {
        var id = HousingManager.GetOwnedHouseId(type);
        return id.Id is 0 or ulong.MaxValue || id.TerritoryTypeId is 0 or ushort.MaxValue ? null : id;
    }

    public static bool IsInside(HouseId house)
    {
        var housing = HousingManager.Instance();
        return housing->IsInside() && housing->GetCurrentIndoorHouseId().Id == house.Id;
    }
}
