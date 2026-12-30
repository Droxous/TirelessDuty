using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.DeepDungeons;

/// <summary>What the game knows about the floor.</summary>
/// <param name="Dungeon">The number of <see cref="DeepDungeon"/>.</param>
/// <param name="Room">Where the character is, or -1.</param>
/// <param name="Gear">The strength of the weapon and the armor together.</param>
internal sealed record DeepDungeonState(
    int Dungeon, int Floor, DeepDungeonMap Map, int Room, bool IsPassageOpen, bool IsReturnOpen, int Gear, IReadOnlyList<PomanderSlot> Items)
{
    /// <summary>The way is open once this many of its lights burn.</summary>
    private const int Open = 11;

    /// <summary>Null outside of a deep dungeon.</summary>
    public static unsafe DeepDungeonState? Read()
    {
        var director = EventFramework.Instance()->GetInstanceContentDeepDungeon();
        if (director == null || director->Floor == 0)
            return null;

        var rooms = new DeepDungeonRoom[DeepDungeonMap.Size];
        for (var i = 0; i < rooms.Length; i++)
            rooms[i] = (DeepDungeonRoom)director->MapData[i];

        var room = -1;
        var own = Svc.Objects.LocalPlayer?.EntityId ?? 0;
        foreach (ref var member in director->Party)
        {
            if (own != 0 && member.EntityId == own)
                room = member.RoomIndex;
        }

        return new DeepDungeonState(director->DeepDungeonId, director->Floor, new DeepDungeonMap(rooms), room,
            director->PassageProgress >= Open, director->ReturnProgress >= Open, director->WeaponLevel + director->ArmorLevel, ReadItems(director));
    }

    public static unsafe void Use(PomanderSlot slot)
    {
        var director = EventFramework.Instance()->GetInstanceContentDeepDungeon();
        if (director != null)
            director->UsePomander((uint)slot.Index);
    }

    private static unsafe List<PomanderSlot> ReadItems(FFXIVClientStructs.FFXIV.Client.Game.InstanceContent.InstanceContentDeepDungeon* director)
    {
        var items = new List<PomanderSlot>();
        if (Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.DeepDungeon>().GetRowOrDefault(director->DeepDungeonId) is not { } dungeon)
            return items;
        for (var i = 0; i < Math.Min(director->Items.Length, dungeon.PomanderSlot.Count); i++)
        {
            var item = PomanderRules.FromRow((byte)dungeon.PomanderSlot[i].RowId);
            ref var slot = ref director->Items[i];
            if (item != Pomander.None && slot.Count > 0)
                items.Add(new PomanderSlot(i, item, slot.Count, slot.IsUsable, slot.IsActive));
        }

        return items;
    }
}

/// <summary>What stands on the floors. The numbers are from the game's EObjName and Treasure sheets, NecroLens (MIT) and BossMod (BSD-3).</summary>
internal static class DeepDungeonThings
{
    private const uint SilverChest = 2007357;
    private const uint GoldChest = 2007358;

    /// <summary>The cairn, beacon or pylon that leads down.</summary>
    public static readonly uint[] Passages = [2007188, 2009507, 2013287, 2014756];

    /// <summary>Raises whoever is dead.</summary>
    public static readonly uint[] Returns = [2007187, 2009506, 2013286, 2014755];

    /// <summary>What appears once the boss of a floor is dead.</summary>
    public static readonly uint[] BossExits = [.. Passages, 2005809, .. Returns];

    /// <summary>The way out of the hall behind ten floors, by dungeon.</summary>
    private static readonly uint[] HallExits = [2006016, 2009523, 2013290, 2014757];

    /// <summary>What can lead out of the last floor.</summary>
    public static readonly uint[] LastExits = [.. BossExits, .. HallExits];

    private static readonly uint[] Traps = [2007182, 2007183, 2007184, 2007185, 2007186, 2009504, 2013284, 2014939];

    private static readonly HashSet<uint> Mimics =
        [2566, 5832, 5834, 5835, 6362, 6363, 7392, 7393, 7394, 15997, 15998, 15999, 16002, 16003, 18889, 18890];

    /// <summary>A potion that heals over time, by dungeon.</summary>
    private static readonly uint[] Potions = [20309, 23163, 38944, 47102];

    /// <summary>An enemy with this is far too strong.</summary>
    private const uint DreadBeast = 2056;

    public static uint PotionOf(int dungeon) => dungeon > 0 && dungeon <= Potions.Length ? Potions[dungeon - 1] : 0;

    public static DeepDungeonChestKind? ChestOf(IGameObject thing) => thing switch
    {
        { ObjectKind: ObjectKind.Treasure } => DeepDungeonChestKind.Bronze,
        { ObjectKind: ObjectKind.EventObj, BaseId: SilverChest } => DeepDungeonChestKind.Silver,
        { ObjectKind: ObjectKind.EventObj, BaseId: GoldChest } => DeepDungeonChestKind.Gold,
        _ => null,
    };

    public static bool IsTrap(IGameObject thing) => thing.ObjectKind == ObjectKind.EventObj && Traps.Contains(thing.BaseId);

    public static bool IsMimic(IBattleNpc enemy) => Mimics.Contains(enemy.BaseId);

    public static bool IsDreadful(IBattleNpc enemy) => enemy.StatusList.Any(x => x.StatusId == DreadBeast);

    /// <summary>The door of the hall that the game leads into behind ten floors. Null anywhere else.</summary>
    public static uint? HallExit() => Player.InDuty ? null :
        Svc.Objects.FirstOrDefault(x => x is { ObjectKind: ObjectKind.EventObj, IsTargetable: true } && HallExits.Contains(x.BaseId))?.BaseId;
}
