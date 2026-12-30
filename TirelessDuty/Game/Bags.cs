using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;

namespace TirelessDuty.Game;

/// <summary>What is in one slot.</summary>
internal sealed record BagItem(InventoryType Container, int Slot, uint Id, int Quantity, bool IsHq, Item Data);

/// <summary>The bags and the armoury chest. Framework thread only.</summary>
internal static unsafe class Bags
{
    private const uint HighQuality = 1_000_000;
    private const int FullBond = 10000;
    private const int GearSlots = 13;
    private const uint DesynthQuest = 65688;
    private const int CrafterLevel = 30;

    /// <summary>The game lists this one for desynthesis, but it can't be taken apart.</summary>
    private const uint Refused = 10146;

    public static readonly InventoryType[] Own = [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    public static readonly InventoryType[] Armoury =
    [
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
        InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    ];

    private static readonly Dictionary<uint, HashSet<uint>> JobsByCategory = [];
    private static HashSet<uint>? keepsakes;

    public static List<BagItem> Read(IEnumerable<InventoryType> containers)
    {
        var items = new List<BagItem>();
        foreach (var type in containers)
        {
            var container = InventoryManager.Instance()->GetInventoryContainer(type);
            if (container == null || !container->IsLoaded)
                continue;
            for (var slot = 0; slot < container->Size; slot++)
            {
                var item = container->GetInventorySlot(slot);
                if (item != null && item->ItemId != 0 && Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(item->ItemId) is { } data)
                    items.Add(new BagItem(type, slot, item->ItemId, item->Quantity, item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality), data));
            }
        }

        return items;
    }

    /// <summary>What there is of an item or a currency, whatever its quality, but without what is worn.</summary>
    public static int Count(uint id) => Read([.. Own, .. Armoury, InventoryType.Currency, InventoryType.Crystals]).Where(x => x.Id == id).Sum(x => x.Quantity);

    public static int CountWithWorn(uint id) => Count(id) + Read([InventoryType.EquippedItems]).Where(x => x.Id == id).Sum(x => x.Quantity);

    /// <summary>How many there are of each item, without currencies.</summary>
    public static Dictionary<uint, int> Counts() => Read([.. Own, .. Armoury]).GroupBy(x => x.Id).ToDictionary(x => x.Key, x => x.Sum(y => y.Quantity));

    public static int CountIn(uint id, bool isHq) => InventoryManager.Instance()->GetInventoryItemCount(id, isHq, false, false);

    public static bool IsStillThere(BagItem item)
    {
        var slot = InventoryManager.Instance()->GetInventorySlot(item.Container, item.Slot);
        return slot != null && slot->ItemId == item.Id && slot->Quantity == item.Quantity && slot->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality) == item.IsHq;
    }

    public static void Use(uint id, bool isHq = false) => AgentInventoryContext.Instance()->UseItem(isHq ? id + HighQuality : id);

    /// <summary>Puts gear on from where it is now. What was worn goes there in exchange.</summary>
    public static void Wear(InventoryType container, int slot, int equipmentSlot) =>
        InventoryManager.Instance()->MoveItemSlot(container, (ushort)slot, InventoryType.EquippedItems, (ushort)equipmentSlot, true);

    public static bool IsWorn(uint id, int equipmentSlot)
    {
        var item = InventoryManager.Instance()->GetInventorySlot(InventoryType.EquippedItems, equipmentSlot);
        return item != null && item->ItemId == id;
    }

    /// <summary>How many pieces are ready to give materia, including what is worn.</summary>
    public static int CountBonded()
    {
        var count = 0;
        foreach (var item in Read([.. Own, .. Armoury, InventoryType.EquippedItems]))
        {
            if (IsBonded(item))
                count++;
        }

        return count;
    }

    /// <summary>All gear outside of what is worn, with what speaks for keeping each piece.</summary>
    /// <param name="wanted">What the player collects.</param>
    public static List<(BagItem Item, GearPiece Piece)> Gear(bool withArmoury, IReadOnlySet<uint> wanted)
    {
        var inGearsets = Gearsets.Items();
        var sets = GearsetLevels();
        var skills = QuestManager.IsQuestComplete(DesynthQuest) ? Skills() : [];
        keepsakes ??= [.. Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Cabinet>().Select(x => x.Item.RowId)];
        var gear = new List<(BagItem, GearPiece)>();
        foreach (var item in Read(withArmoury ? [.. Own, .. Armoury] : Own))
        {
            var slots = SlotsOf(item.Data);
            if (slots.Count == 0)
                continue;

            var native = InventoryManager.Instance()->GetInventorySlot(item.Container, item.Slot);
            var jobs = JobsOf(item.Data.ClassJobCategory.RowId);
            var level = (int)item.Data.LevelItem.RowId;
            gear.Add((item, new GearPiece
            {
                ItemId = item.Id,
                IsHq = item.IsHq,
                ItemLevel = level,
                Rarity = item.Data.Rarity,
                // The other quality of it stays as well, in case the player wants to change over.
                IsInGearset = inGearsets.Contains(item.Id) || inGearsets.Contains(item.Id + HighQuality),
                IsUpgrade = sets.Any(x => jobs.Contains(x.Job) && item.Data.LevelEquip <= x.JobLevel && GearRules.IsUpgrade(level, slots, x.Worn)),
                HasMateria = native->GetMateriaCount() > 0,
                IsPersonal = native->GlamourId != 0 || native->Stains[0] != 0 || native->Stains[1] != 0 || native->Flags.HasFlag(InventoryItem.ItemFlags.CompanyCrestApplied),
                IsKeepsake = keepsakes.Contains(item.Id) || wanted.Contains(item.Id),
                IsBonded = IsBonded(item),
                DesynthSkill = item.Data.Desynth > 0 && item.Id != Refused ? skills.GetValueOrDefault(item.Data.ClassJobRepair.RowId) : 0,
                Seals = item.Data.Rarity is 2 or 3 or 7 ? SealsFor((uint)level) : 0,
            }));
        }

        return gear;
    }

    /// <summary>The highest skill there can be: that of the best item that can be taken apart.</summary>
    public static float HighestSkill { get => field > 0 ? field : field = Svc.Data.GetExcelSheet<Item>().Where(x => x.Desynth > 0).Max(x => x.LevelItem.RowId); }

    public static int SealsFor(uint itemLevel) => (int)(Svc.Data.GetExcelSheet<GCSupplyDutyReward>().GetRowOrDefault(itemLevel)?.SealsExpertDelivery ?? 0);

    private static bool IsBonded(BagItem item)
    {
        var native = InventoryManager.Instance()->GetInventorySlot(item.Container, item.Slot);
        return item.Data.MaterializeType > 0 && SlotsOf(item.Data).Count > 0 && !native->IsCollectable() && native->SpiritbondOrCollectability >= FullBond;
    }

    private static List<(uint Job, int JobLevel, int[] Worn)> GearsetLevels()
    {
        var items = Svc.Data.GetExcelSheet<Item>();
        var jobs = Svc.Data.GetExcelSheet<ClassJob>();
        return [.. Gearsets.All().Select(x => (x.Job, (int)Svc.PlayerState.GetClassJobLevel(jobs.GetRow(x.Job)),
            Gearsets.ItemsOf(x.Number).Select(id => (int)(items.GetRowOrDefault(id % HighQuality)?.LevelItem.RowId ?? 0)).ToArray()))];
    }

    private static Dictionary<uint, float> Skills()
    {
        var skills = new Dictionary<uint, float>();
        foreach (var job in Svc.Data.GetExcelSheet<ClassJob>().Where(x => x.RowId is >= 8 and <= 15))
        {
            if (Svc.PlayerState.GetClassJobLevel(job) >= CrafterLevel)
                skills[job.RowId] = PlayerState.Instance()->GetDesynthesisLevel(job.RowId);
        }

        return skills;
    }

    public static bool CanWear(Item item, uint job) => JobsOf(item.ClassJobCategory.RowId).Contains(job);

    /// <summary>Where it is worn. For a ring the first of the two.</summary>
    public static GearPlace? PlaceOf(Item item) => SlotsOf(item) is [var first, ..] && Enum.IsDefined((GearPlace)first) ? (GearPlace)first : null;

    /// <summary>Where it can be worn, in the order that gearsets use as well.</summary>
    private static List<int> SlotsOf(Item item)
    {
        if (item.EquipSlotCategory.ValueNullable is not { RowId: > 0 } category)
            return [];
        sbyte[] uses =
        [
            category.MainHand, category.OffHand, category.Head, category.Body, category.Gloves, category.Waist, category.Legs, category.Feet,
            category.Ears, category.Neck, category.Wrists, category.FingerR, category.FingerL,
        ];
        return [.. Enumerable.Range(0, GearSlots).Where(x => uses[x] == 1)];
    }

    /// <summary>The sheet has one column for each job, named after its English abbreviation.</summary>
    private static HashSet<uint> JobsOf(uint category)
    {
        if (JobsByCategory.TryGetValue(category, out var known))
            return known;

        var jobs = new HashSet<uint>();
        if (Svc.Data.GetExcelSheet<ClassJobCategory>().GetRowOrDefault(category) is { } row)
        {
            object boxed = row;
            foreach (var job in Svc.Data.GetExcelSheet<ClassJob>(Dalamud.Game.ClientLanguage.English))
            {
                if (typeof(ClassJobCategory).GetProperty(job.Abbreviation.ExtractText())?.GetValue(boxed) is true)
                    jobs.Add(job.RowId);
            }
        }

        return JobsByCategory[category] = jobs;
    }
}
