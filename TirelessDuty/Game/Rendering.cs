using FFXIVClientStructs.FFXIV.Client.Graphics.Render;

namespace TirelessDuty.Game;

/// <summary>Whether the game draws the world. Windows are always drawn. Framework thread only.</summary>
internal static unsafe class Rendering
{
    private static bool isHidden;

    public static void Hide(bool on)
    {
        if (on == isHidden)
            return;
        var manager = Manager.Instance();
        if (manager == null)
            return;
        isHidden = on;
        manager->Is3DRenderingDisabled = on;
    }
}
