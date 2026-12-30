using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace TirelessDuty.Game;

/// <summary>The window in which the Grand Company takes gear. Framework thread only.</summary>
internal static unsafe class Delivery
{
    public const string ListWindow = "GrandCompanySupplyList";
    public const string RewardWindow = "GrandCompanySupplyReward";

    /// <summary>"Do you really want to trade a high-quality item?" in the Addon sheet.</summary>
    public const uint HighQualityQuestion = 102434;

    /// <summary>Sergeant Second Class.</summary>
    private const int Rank = 6;

    /// <summary>Free Company actions raise the reward by up to this factor.</summary>
    private const double LargestBonus = 1.15;

    private const uint GearList = 24;
    private const int CountValue = 6;
    private const int EntriesOffset = 0x288;
    private const int MostEntries = 700;
    private const uint HighQuality = 1_000_000;

    public static bool IsUnlocked => Places.OwnCompany is not null && PlayerState.Instance()->GetGrandCompanyRank() >= Rank;

    public static bool IsListOpen
    {
        get
        {
            var addon = GameUi.Get(ListWindow);
            if (addon == null)
                return false;
            var list = addon->UldManager.SearchNodeById(GearList);
            return list != null && list->IsVisible();
        }
    }

    public static bool HasRoomFor(int seals)
    {
        var company = PlayerState.Instance()->GrandCompany;
        return InventoryManager.Instance()->GetCompanySeals(company) + Math.Ceiling(seals * LargestBonus) <= InventoryManager.Instance()->GetMaxCompanySeals(company);
    }

    public static void OpenList()
    {
        var addon = (AddonGrandCompanySupplyList*)GameUi.Get(ListWindow);
        if (addon != null)
            GameUi.Click(&addon->AtkUnitBase, (AtkComponentButton*)addon->ExpertDeliveryRadioButton);
    }

    /// <summary>
    /// The items in the order of the window. Null while it is loading, or when it doesn't look exactly as expected: after a patch
    /// changed the window, handing something in by its place would be a gamble.
    /// </summary>
    public static List<uint>? ReadOffers()
    {
        if (!IsListOpen || GameUi.Number(ListWindow, CountValue) is not (>= 0 and <= MostEntries and var count))
            return null;
        var entries = *(Entry**)((byte*)GameUi.Get(ListWindow) + EntriesOffset);
        if (entries == null)
            return count == 0 ? [] : null;

        var items = Svc.Data.GetExcelSheet<Item>();
        var offers = new List<uint>();
        for (var i = 0; i < count; i++)
        {
            var id = entries[i].ItemId % HighQuality;
            if (items.GetRowOrDefault(id) is not { RowId: > 0 } item || entries[i].Seals <= 0 || entries[i].Seals != Bags.SealsFor(item.LevelItem.RowId))
            {
                Svc.Log.Warning($"Unexpected entry {i} of {count} in the delivery window: item {entries[i].ItemId}, {entries[i].Seals} seals");
                return null;
            }

            offers.Add(id);
        }

        return offers;
    }

    /// <summary>Asks for an entry. Nothing is handed over until the next window is confirmed.</summary>
    public static void Select(int index)
    {
        var addon = GameUi.Get(ListWindow);
        if (addon == null)
            return;
        var values = stackalloc AtkValue[3];
        values[0] = new AtkValue { Type = AtkValueType.Int, Int = 1 };
        values[1] = new AtkValue { Type = AtkValueType.Int, Int = index };
        values[2] = default;
        addon->FireCallback(3, values, true);
    }

    /// <summary>Returns false while the button isn't ready.</summary>
    public static bool Confirm()
    {
        var addon = (AddonGrandCompanySupplyReward*)GameUi.Get(RewardWindow);
        return addon != null && GameUi.Click(&addon->AtkUnitBase, addon->DeliverButton);
    }

    /// <summary>One line, as the window keeps it.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 0x98)]
    private struct Entry
    {
        [FieldOffset(0x78)]
        public int Seals;

        [FieldOffset(0x84)]
        public uint ItemId;
    }
}
