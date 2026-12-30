using System.Numerics;
using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;
using TirelessDuty.Plugins;

namespace TirelessDuty.DeepDungeons;

/// <summary>Tells Tireless Navigation to walk around traps, and Palantir knows where they can be. Works without both of them.</summary>
internal sealed class TrapAreas : IDisposable
{
    /// <summary>The way on foot, and not in the air.</summary>
    private const byte OnFoot = 1;

    /// <summary>For places where a trap may be: a detour of so many yalms is fine. Zero would close them completely.</summary>
    private const float Detour = 15;

    private readonly ICallGateSubscriber<uint, Vector2[], float, byte, float, Task<string>> add =
        Svc.PluginInterface.GetIpcSubscriber<uint, Vector2[], float, byte, float, Task<string>>("MappingTheRealm.AddAvoidanceArea");
    private readonly ICallGateSubscriber<string, Task<bool>> remove =
        Svc.PluginInterface.GetIpcSubscriber<string, Task<bool>>("MappingTheRealm.RemoveAvoidanceArea");
    private readonly ICallGateSubscriber<ushort, List<Vector3>> getTraps = Svc.PluginInterface.GetIpcSubscriber<ushort, List<Vector3>>("Palantir.GetTraps");

    private readonly Dictionary<DeepDungeonTrap, Task<string>?> areas = [];

    /// <summary>Everywhere in this place where a trap was found by anyone.</summary>
    public IReadOnlyList<Vector3> ReadPossible() => Ipc.Ask(() => this.getTraps.InvokeFunc((ushort)Svc.ClientState.TerritoryType), null!) ?? [];

    /// <summary>Only what changed is sent, because the way is looked at again each time.</summary>
    public void Set(IReadOnlyList<DeepDungeonTrap> traps)
    {
        foreach (var old in this.areas.Keys.Except(traps).ToList())
        {
            this.Remove(this.areas[old]);
            this.areas.Remove(old);
        }

        foreach (var trap in traps.Where(x => !this.areas.ContainsKey(x)))
        {
            this.areas[trap] = Ipc.Ask<Task<string>?>(() => this.add.InvokeFunc(Svc.ClientState.TerritoryType, [new Vector2(trap.At.X, trap.At.Z)],
                DeepDungeonTraps.Radius, OnFoot, trap.IsCertain ? 0 : Detour), null);
        }
    }

    public void Dispose() => this.Set([]);

    private void Remove(Task<string>? area) => area?.ContinueWith(x =>
    {
        // Someone has to look at the exception.
        if (x.Exception is null)
            Ipc.Tell(() => this.remove.InvokeFunc(x.Result));
    }, TaskContinuationOptions.ExecuteSynchronously);
}
