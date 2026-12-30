using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;
using TirelessDuty.Driving;

namespace TirelessDuty.Plugins;

/// <summary>
/// What other plugins can ask of this one, under "TirelessDuty.". While AutoDuty isn't installed the calls that Tireless makes
/// to it are answered too, so Tireless runs its dungeons here without a change.
/// </summary>
internal sealed class Endpoints : IDisposable
{
    private const string AutoDuty = "AutoDuty";
    private const int Version = 1;

    private readonly App app;
    private readonly AutoDutyAnswers answers = new();
    private readonly List<ICallGateProvider> own = [];
    private readonly List<ICallGateProvider> forAutoDuty = [];

    public Endpoints(App app)
    {
        this.app = app;
        this.Answer(this.own, "TirelessDuty.ApiVersion", () => Version);
        this.Answer(this.own, "TirelessDuty.IsRunning", () => app.Session.IsRunning);
        this.Answer(this.own, "TirelessDuty.GetStatus", () => app.Session.Status);
        this.Answer<uint, bool>(this.own, "TirelessDuty.HasPath", territory => app.Paths.Find(territory) is not null);
        // The mode is 0 for Duty Support, 1 for other players and 2 for an unrestricted party. An empty answer means that it works.
        this.Answer<uint, int, string>(this.own, "TirelessDuty.GetProblem", (duty, mode) => this.FindProblem(duty, mode) ?? "");
        this.Answer<uint, int, int, string>(this.own, "TirelessDuty.Run", (duty, mode, runs) =>
            this.FindProblem(duty, mode) ?? app.Session.Start([PlanEntry.Duty(duty, (EntryMode)mode, runs)], new StopRules(), ForOthers(true)) ?? "");
        this.Act(this.own, "TirelessDuty.Stop", () => app.Session.Stop("Stopped by another plugin."));
        this.Refresh();
    }

    public bool AnswersForAutoDuty => this.forAutoDuty.Count > 0;

    /// <summary>To be called when plugins or the settings change.</summary>
    public void Refresh()
    {
        var installed = Svc.PluginInterface.InstalledPlugins.Any(x => x.InternalName == AutoDuty);
        var wanted = this.app.Config.AnswerForAutoDuty && !installed;
        if (wanted == this.AnswersForAutoDuty)
            return;

        if (!wanted)
        {
            // Its calls are its own by now, so they aren't taken away from it.
            if (!Ipc.IsLoaded(AutoDuty))
                Remove(this.forAutoDuty);
            this.forAutoDuty.Clear();
            return;
        }

        this.Answer<uint, bool>(this.forAutoDuty, "AutoDuty.ContentHasPath", this.CanPlay);
        this.Answer(this.forAutoDuty, "AutoDuty.IsStopped", () => !this.app.Session.IsRunning);
        this.Act(this.forAutoDuty, "AutoDuty.Stop", () => this.app.Session.Stop("Stopped by another plugin."));
        this.Answer<string, string>(this.forAutoDuty, "AutoDuty.GetConfig", this.answers.Get);
        this.Act<string, object>(this.forAutoDuty, "AutoDuty.SetConfig", (key, value) =>
        {
            if (!this.answers.Set(key, value?.ToString() ?? ""))
                Svc.Log.Warning($"Another plugin asked for {key} = {value}, which Tireless Duty can't do");
        });
        this.Act<string, bool>(this.forAutoDuty, "AutoDuty.PluginConfig", (_, on) =>
        {
            if (!on)
                this.answers.Reset();
        });
        this.Act<string, uint, int, bool>(this.forAutoDuty, "AutoDuty.RunForPlugin", (plugin, territory, runs, _) => this.RunFor(plugin, territory, runs));
    }

    public void Dispose()
    {
        Remove(this.own);
        if (!Ipc.IsLoaded(AutoDuty))
            Remove(this.forAutoDuty);
    }

    private static SessionOptions ForOthers(bool loot) => new() { Bare = true, Loot = loot };

    private bool CanPlay(uint territory) =>
        this.app.Catalog.DutyIn(territory) is { } duty && (this.app.Paths.Find(territory) is not null || duty.Kind == DutyKind.Trial);

    private string? FindProblem(uint duty, int mode)
    {
        if (!Enum.IsDefined((EntryMode)mode))
            return "This way to enter a duty doesn't exist.";
        // Only the player decides that the character plays with strangers.
        if ((EntryMode)mode == EntryMode.Matched && !this.app.Config.OthersMayMatch)
            return "Other plugins may not queue with real players. That can be allowed in Tireless Duty's settings.";
        return this.app.Session.FindProblem([PlanEntry.Duty(duty, (EntryMode)mode)]);
    }

    private void RunFor(string plugin, uint territory, int runs)
    {
        var problem = this.answers.Mode is not { } mode ? "Duties with other players have to be started in Tireless Duty itself."
            : this.app.Catalog.DutyIn(territory) is not { } duty ? "Tireless Duty doesn't know this duty."
            : this.app.Session.Start([PlanEntry.Duty(duty.Id, mode, Math.Max(runs, 1))], new StopRules { FreeSlots = 0, Failures = 1 }, ForOthers(this.answers.Loot));
        if (problem is not null)
            Svc.Chat.PrintError($"{plugin} couldn't start a duty: {problem}", "Tireless Duty");
    }

    private static void Remove(List<ICallGateProvider> gates)
    {
        foreach (var gate in gates)
        {
            gate.UnregisterFunc();
            gate.UnregisterAction();
        }

        gates.Clear();
    }

    private void Answer<T>(List<ICallGateProvider> list, string name, Func<T> answer)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T>(name);
        gate.RegisterFunc(answer);
        list.Add(gate);
    }

    private void Answer<T1, T>(List<ICallGateProvider> list, string name, Func<T1, T> answer)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T1, T>(name);
        gate.RegisterFunc(answer);
        list.Add(gate);
    }

    private void Answer<T1, T2, T>(List<ICallGateProvider> list, string name, Func<T1, T2, T> answer)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T1, T2, T>(name);
        gate.RegisterFunc(answer);
        list.Add(gate);
    }

    private void Answer<T1, T2, T3, T>(List<ICallGateProvider> list, string name, Func<T1, T2, T3, T> answer)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T1, T2, T3, T>(name);
        gate.RegisterFunc(answer);
        list.Add(gate);
    }

    private void Act(List<ICallGateProvider> list, string name, Action action)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<object>(name);
        gate.RegisterAction(action);
        list.Add(gate);
    }

    private void Act<T1, T2>(List<ICallGateProvider> list, string name, Action<T1, T2> action)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T1, T2, object>(name);
        gate.RegisterAction(action);
        list.Add(gate);
    }

    private void Act<T1, T2, T3, T4>(List<ICallGateProvider> list, string name, Action<T1, T2, T3, T4> action)
    {
        var gate = Svc.PluginInterface.GetIpcProvider<T1, T2, T3, T4, object>(name);
        gate.RegisterAction(action);
        list.Add(gate);
    }
}
