using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TirelessDuty.Game;

/// <summary>Small helpers around native windows. Framework thread only.</summary>
internal static unsafe class GameUi
{
    public const string YesNo = "SelectYesno";
    public const string DutyReady = "ContentsFinderConfirm";

    public static AtkUnitBase* Get(string name)
    {
        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null)
            return null;

        var addon = manager->GetAddonByName(name);
        return addon != null && addon->IsVisible && addon->IsReady && addon->UldManager.LoadedState == AtkLoadState.Loaded ? addon : null;
    }

    public static bool IsOpen(string name) => Get(name) != null;

    /// <summary>Reports a user interaction to a window, the same way its own buttons do.</summary>
    public static bool Send(string name, int argument)
    {
        var addon = Get(name);
        return addon != null && addon->FireCallbackInt(argument);
    }

    public static void Close(string name)
    {
        var addon = Get(name);
        if (addon != null)
            addon->Close(true);
    }

    public static bool Answer(bool yes)
    {
        if (!IsOpen(YesNo))
            return false;
        Send(YesNo, yes ? 0 : 1);
        return true;
    }
}
