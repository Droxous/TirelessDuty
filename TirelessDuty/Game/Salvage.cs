using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TirelessDuty.Game;

/// <summary>Taking gear apart for materials. Framework thread only.</summary>
internal static unsafe class Salvage
{
    public const string Window = "SalvageDialog";

    /// <summary>One piece can give this many different items.</summary>
    public const int SlotsNeeded = 3;

    private static readonly string[] Windows = [Window, "SalvageResult", "SalvageAutoDialog"];

    public static bool IsWorking => Svc.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Occupied39];

    /// <summary>Asks for an item. Nothing happens to it until <see cref="Confirm"/>.</summary>
    public static void Begin(BagItem item)
    {
        var native = InventoryManager.Instance()->GetInventorySlot(item.Container, item.Slot);
        if (native != null && native->ItemId == item.Id)
            AgentSalvage.Instance()->SalvageItem(native);
    }

    /// <summary>Whether the open question is about exactly this item.</summary>
    public static bool IsAbout(BagItem item)
    {
        ref var asked = ref AgentSalvage.Instance()->DesynthItemSlot;
        var (container, slot) = asked.IsSymbolic ? ((InventoryType)asked.LinkedInventoryType, (int)asked.LinkedItemSlot) : (asked.Container, (int)asked.Slot);
        return GameUi.IsOpen(Window) && container == item.Container && slot == item.Slot && Bags.IsStillThere(item);
    }

    public static void Confirm()
    {
        var values = stackalloc AtkValue[2];
        values[0] = new AtkValue { Type = AtkValueType.Int, Int = 0 };
        values[1] = new AtkValue { Type = AtkValueType.Bool, Byte = 1 };
        var result = default(AtkValue);
        AgentSalvage.Instance()->AgentInterface.ReceiveEvent(&result, values, 2, 1);
    }

    public static void Close()
    {
        foreach (var name in Windows)
            GameUi.Close(name);
    }
}
