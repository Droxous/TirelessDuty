using Dalamud.Plugin.Ipc;

namespace TirelessDuty.Plugins;

/// <summary>Crafts lists.</summary>
internal sealed class Artisan
{
    public const string Name = "Artisan";

    private readonly ICallGateSubscriber<Dictionary<int, string>> lists = Svc.PluginInterface.GetIpcSubscriber<Dictionary<int, string>>("Artisan.GetLists");
    private readonly ICallGateSubscriber<int, object> start = Svc.PluginInterface.GetIpcSubscriber<int, object>("Artisan.StartListById");
    private readonly ICallGateSubscriber<bool> isRunning = Svc.PluginInterface.GetIpcSubscriber<bool>("Artisan.IsListRunning");
    private readonly ICallGateSubscriber<bool> isStopped = Svc.PluginInterface.GetIpcSubscriber<bool>("Artisan.GetStopRequest");
    private readonly ICallGateSubscriber<bool, object> stop = Svc.PluginInterface.GetIpcSubscriber<bool, object>("Artisan.SetStopRequest");

    public bool IsAvailable => this.lists.HasFunction && this.start.HasAction && this.stop.HasAction;

    public Dictionary<int, string> Lists => Ipc.Ask(this.lists.InvokeFunc, []);

    public bool IsRunning => Ipc.Ask(this.isRunning.InvokeFunc, false);

    /// <summary>It was told to stop, and goes on where it was once it may.</summary>
    public bool IsStopped => Ipc.Ask(this.isStopped.InvokeFunc, false);

    public void Start(int list) => Ipc.Tell(() => this.start.InvokeAction(list));

    public void Stop(bool on) => Ipc.Tell(() => this.stop.InvokeAction(on));
}
