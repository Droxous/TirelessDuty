using System.Globalization;
using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;

namespace TirelessDuty.Plugins;

/// <summary>Moves during fights with BossMod or BossModReborn, which answer the same calls.</summary>
internal sealed class BossMod : IDisposable
{
    private const string Prefix = "BossMod.";
    private const string PresetName = "Tireless Duty";
    private const string Movement = "BossMod.Autorotation.MiscAI.NormalMovement";
    private const string Positional = "BossMod.Autorotation.MiscAI.GoToPositional";
    private const string Distance = "BossMod.Autorotation.MiscAI.StayCloseToTarget";

    private const string Preset = $$"""
        {
          "Name": "{{PresetName}}",
          "Modules": {
            "{{Movement}}": [{ "Track": "Destination", "Option": "Pathfind" }],
            "{{Distance}}": [{ "Track": "range", "Option": "2.6" }],
            "{{Positional}}": [{ "Track": "Positional", "Option": "Any" }]
          }
        }
        """;

    private readonly ICallGateSubscriber<string, bool, bool> create = Svc.PluginInterface.GetIpcSubscriber<string, bool, bool>(Prefix + "Presets.Create");
    private readonly ICallGateSubscriber<string?> active = Svc.PluginInterface.GetIpcSubscriber<string?>(Prefix + "Presets.GetActive");
    private readonly ICallGateSubscriber<string, bool> activate = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "Presets.SetActive");
    private readonly ICallGateSubscriber<bool> clear = Svc.PluginInterface.GetIpcSubscriber<bool>(Prefix + "Presets.ClearActive");
    private readonly ICallGateSubscriber<string, string, string, string, bool> set =
        Svc.PluginInterface.GetIpcSubscriber<string, string, string, string, bool>(Prefix + "Presets.AddTransientStrategy");
    private readonly ICallGateSubscriber<uint, bool> hasModule = Svc.PluginInterface.GetIpcSubscriber<uint, bool>(Prefix + "HasModuleByDataId");

    private readonly ICallGateSubscriber<string, bool, bool> disable = Svc.PluginInterface.GetIpcSubscriber<string, bool, bool>(Prefix + "Configuration.DisableModule");

    private readonly Dictionary<uint, bool> modules = [];
    private readonly HashSet<string> disabled = [];
    private string? previous;
    private bool isOn;
    private bool isMoving;
    private bool mayMove;

    public bool IsAvailable => this.activate.HasFunction;

    /// <summary>Whether it knows the mechanics of this enemy.</summary>
    public bool Knows(uint baseId)
    {
        if (!this.modules.TryGetValue(baseId, out var known))
            this.modules[baseId] = known = this.IsAvailable && Ipc.Ask(() => this.hasModule.InvokeFunc(baseId), false);
        return known;
    }

    public void Start(JobRole role, Configuration config)
    {
        if (!this.IsAvailable)
            return;
        if (!this.isOn)
            this.previous = Ipc.Ask(this.active.InvokeFunc, null);
        Ipc.Ask(() => this.create.InvokeFunc(Preset, true), false);
        if (!Ipc.Ask(() => this.activate.InvokeFunc(PresetName), false))
        {
            Svc.Log.Warning("BossMod didn't take the preset, so it won't move the character");
            return;
        }

        // The preset starts with it.
        this.isOn = this.isMoving = this.mayMove = true;
        var range = role is JobRole.Ranged or JobRole.Healer ? config.FarRange : config.MeleeRange;
        Ipc.Ask(() => this.set.InvokeFunc(PresetName, Distance, "range", range.ToString("0.#", CultureInfo.InvariantCulture)), false);
        if (role == JobRole.Melee && config.KeepBehind)
            Ipc.Ask(() => this.set.InvokeFunc(PresetName, Positional, "Positional", "Rear"), false);
    }

    /// <summary>What it knows about one boss, by the name it has there. Comes back on when the duty is over.</summary>
    public void SetModule(string name, bool on)
    {
        if (this.disable.HasFunction && (on ? this.disabled.Remove(name) : this.disabled.Add(name)))
            Ipc.Ask(() => this.disable.InvokeFunc(name, !on), false);
    }

    /// <summary>A path can forbid it for a while.</summary>
    public void Allow(bool on) => this.mayMove = on;

    /// <summary>To be told all the time. While the navigation walks both would pull at the character.</summary>
    public void SetMoving(bool on)
    {
        on &= this.mayMove;
        if (!this.isOn || on == this.isMoving)
            return;
        this.isMoving = on;
        Ipc.Ask(() => this.set.InvokeFunc(PresetName, Movement, "Destination", on ? "Pathfind" : "None"), false);
    }

    /// <summary>Gives back the preset that was on before.</summary>
    public void Stop()
    {
        foreach (var module in this.disabled.ToList())
            this.SetModule(module, true);
        if (!this.isOn)
            return;
        this.isOn = false;
        // The player chose another one in the meantime.
        if (Ipc.Ask(this.active.InvokeFunc, null) is { } now && now != PresetName)
            return;
        if (this.previous is { Length: > 0 } name && name != PresetName)
            Ipc.Ask(() => this.activate.InvokeFunc(name), false);
        else
            Ipc.Ask(this.clear.InvokeFunc, false);
    }

    public void Dispose() => this.Stop();
}
