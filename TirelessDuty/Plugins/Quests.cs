using Dalamud.Plugin.Ipc;
using Lumina.Excel.Sheets;

namespace TirelessDuty.Plugins;

/// <summary>Lets Tireless do the quest that opens a duty. Its calls still have the name of the plugin it comes from.</summary>
internal sealed class Quests
{
    private const string Prefix = "Questionable.";

    private readonly ICallGateSubscriber<string, bool> hasPath = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "HasQuestPath");
    private readonly ICallGateSubscriber<string, bool> isReady = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "IsReadyToAcceptQuest");
    private readonly ICallGateSubscriber<string, bool> isAccepted = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "IsQuestAccepted");
    private readonly ICallGateSubscriber<string, bool> start = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "StartSingleQuest");
    private readonly ICallGateSubscriber<bool> isRunning = Svc.PluginInterface.GetIpcSubscriber<bool>(Prefix + "IsRunning");

    public bool IsBusy => Ipc.Ask(this.isRunning.InvokeFunc, false);

    /// <summary>Returns why it can't be done now, or null.</summary>
    public string? FindProblem(Quest quest)
    {
        if (!this.start.HasFunction)
            return "Tireless isn't installed.";
        if (this.IsBusy)
            return "Tireless is busy already.";
        var id = IdOf(quest);
        if (!Ipc.Ask(() => this.hasPath.InvokeFunc(id), false))
            return "Tireless doesn't know the way through this quest.";
        return Ipc.Ask(() => this.isReady.InvokeFunc(id), false) || Ipc.Ask(() => this.isAccepted.InvokeFunc(id), false)
            ? null
            : "You can't accept this quest yet. Another one, or your level, comes first.";
    }

    public string? Start(Quest quest) =>
        this.FindProblem(quest) ?? (Ipc.Ask(() => this.start.InvokeFunc(IdOf(quest)), false) ? null : "Tireless didn't start the quest.");

    /// <summary>The number without the part that all quests have in common.</summary>
    private static string IdOf(Quest quest) => ((ushort)quest.RowId).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
