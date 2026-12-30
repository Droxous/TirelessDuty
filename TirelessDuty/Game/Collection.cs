using Lumina.Excel.Sheets;

namespace TirelessDuty.Game;

/// <summary>What the player has learned for good: mounts, minions, cards, music and so on.</summary>
internal static class Collection
{
    public static bool Has(uint item) => Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(item) is { } row && Svc.Unlocks.IsItemUnlockable(row) && Svc.Unlocks.IsItemUnlocked(row);
}
