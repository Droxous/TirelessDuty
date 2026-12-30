using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace TirelessDuty.Game;

/// <summary>The player's own gearsets, with the numbers that the game shows.</summary>
internal static unsafe class Gearsets
{
    private const int Most = 100;

    private static RaptureGearsetModule* Module => RaptureGearsetModule.Instance();

    /// <summary>The number of the one that is worn, or zero.</summary>
    public static int Worn => Module->CurrentGearsetIndex + 1;

    public static bool Exists(int number) => number is > 0 and <= Most && Module->IsValidGearset(number - 1);

    public static bool IsWorn(int number) => Worn == number && Player.JobId == JobOf(number);

    public static uint JobOf(int number) => Exists(number) ? Module->GetGearset(number - 1)->ClassJob : 0u;

    public static void Wear(int number) => Module->EquipGearset(number - 1);

    /// <summary>Saves what is worn now to the gearset that is worn.</summary>
    public static bool Save() => Exists(Worn) && Module->UpdateGearset(Worn - 1) >= 0;

    public static List<(int Number, uint Job, string Name)> All()
    {
        var all = new List<(int, uint, string)>();
        for (var number = 1; number <= Most; number++)
        {
            if (Exists(number))
                all.Add((number, Module->GetGearset(number - 1)->ClassJob, Module->GetGearset(number - 1)->NameString));
        }

        return all;
    }

    /// <summary>Every item that is part of any gearset, with 1000000 added when it is of high quality.</summary>
    public static HashSet<uint> Items()
    {
        var items = new HashSet<uint>();
        for (var number = 1; number <= Most; number++)
        {
            if (!Exists(number))
                continue;
            foreach (ref var item in Module->GetGearset(number - 1)->Items)
            {
                if (item.ItemId != 0)
                    items.Add(item.ItemId);
            }
        }

        return items;
    }
}
