using Dalamud.Utility.Signatures;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace TirelessDuty.Crucible;

/// <summary>Sells what is in the bag. The shop's window has no simple click for that, so the game's own functions do it.</summary>
internal sealed unsafe class CrucibleSales
{
    private delegate void SellDelegate(InstanceContentDirector* director, uint slot);

#pragma warning disable CS0649 // Set by the signatures.
    [Signature("E8 ?? ?? ?? ?? EB ?? 83 F9 ?? 73")]
    private readonly SellDelegate? sellItem;

    [Signature("E8 ?? ?? ?? ?? 84 C0 75 ?? 41 C7 86")]
    private readonly SellDelegate? sellGear;
#pragma warning restore CS0649

    public CrucibleSales()
    {
        try
        {
            Svc.Interop.InitializeFromAttributes(this);
        }
        catch (Exception e)
        {
            // After a game update only the selling doesn't work.
            Svc.Log.Error(e, "Nothing can be sold in the Crucible");
        }
    }

    /// <summary>Returns false when it isn't possible.</summary>
    public bool Sell(int slot, bool gear)
    {
        var director = EventFramework.Instance()->GetInstanceContentDirector();
        if ((gear ? this.sellGear : this.sellItem) is not { } sell || director == null || director->InstanceContentType != InstanceContentType.CrucibleOfTheUnbroken)
            return false;
        sell(director, (uint)slot);
        return true;
    }
}
