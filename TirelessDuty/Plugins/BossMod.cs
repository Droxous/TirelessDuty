using System.Globalization;
using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;

namespace TirelessDuty.Plugins;

/// <summary>Moves during fights with Tireless Boss, BossMod or BossModReborn, which answer the same calls. The first one can do more.</summary>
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
    private readonly ICallGateSubscriber<List<string>> allActive = Svc.PluginInterface.GetIpcSubscriber<List<string>>(Prefix + "Presets.GetActiveList");
    private readonly ICallGateSubscriber<string, bool> activate = Svc.PluginInterface.GetIpcSubscriber<string, bool>(Prefix + "Presets.SetActive");
    private readonly ICallGateSubscriber<bool> clear = Svc.PluginInterface.GetIpcSubscriber<bool>(Prefix + "Presets.ClearActive");
    private readonly ICallGateSubscriber<string, string, string, string, bool> set =
        Svc.PluginInterface.GetIpcSubscriber<string, string, string, string, bool>(Prefix + "Presets.AddTransientStrategy");
    private readonly ICallGateSubscriber<uint, bool> hasModule = Svc.PluginInterface.GetIpcSubscriber<uint, bool>(Prefix + "HasModuleByDataId");

    private readonly ICallGateSubscriber<string, bool, bool> disable = Svc.PluginInterface.GetIpcSubscriber<string, bool, bool>(Prefix + "Configuration.DisableModule");

    private readonly ICallGateSubscriber<bool> inDanger = Svc.PluginInterface.GetIpcSubscriber<bool>("TirelessBoss.IsInDanger");
    private readonly ICallGateSubscriber<int> deaths = Svc.PluginInterface.GetIpcSubscriber<int>("TirelessBoss.GetDeathCount");
    private readonly ICallGateSubscriber<string> lastDeath = Svc.PluginInterface.GetIpcSubscriber<string>("TirelessBoss.GetLastDeath");

    private readonly Dictionary<uint, bool> modules = [];
    private readonly HashSet<string> disabled = [];
    private const string AvariceData = "Avarice.PositionalStatus";

    private string? previous;
    private string positional = "Any";
    private bool usesAvarice;
    private uint[]? avarice;
    private bool isOn;
    private bool isMoving;
    private bool isClose;

    /// <summary>From this many enemies on it is worth it to hit all of them.</summary>
    private const int Group = 3;
    private bool mayMove;

    private static readonly TimeSpan StartAgain = TimeSpan.FromSeconds(3);

    /// <summary>What it was started with, as long as it should be on.</summary>
    private (JobRole Role, Configuration Config)? wanted;
    private DateTime startedAt;

    /// <summary>It was switched off or updated in between, so it doesn't know the preset anymore.</summary>
    private bool wasGone;

    public bool IsAvailable => this.activate.HasFunction;

    /// <summary>Which one of them it is.</summary>
    public string Name => !this.IsAvailable ? "" : this.inDanger.HasFunction ? "Tireless Boss" : Ipc.IsLoaded("BossModReborn") ? "BossModReborn" : Ipc.IsLoaded("TirelessBoss") ? "Tireless Boss, but an older version" : "BossMod";

    /// <summary>Whether the character stands somewhere that is about to be hit. Only Tireless Boss knows, also outside of fights.</summary>
    public bool IsInDanger => this.inDanger.HasFunction && Ipc.Ask(this.inDanger.InvokeFunc, false);

    /// <summary>Goes up with every defeat that Tireless Boss can explain.</summary>
    public int DeathCount => this.deaths.HasFunction ? Ipc.Ask(this.deaths.InvokeFunc, 0) : 0;

    /// <summary>What went wrong the last time, or empty.</summary>
    public string LastDeath => this.lastDeath.HasFunction ? Ipc.Ask(this.lastDeath.InvokeFunc, "") : "";

    /// <summary>Whether it knows the mechanics of this enemy.</summary>
    public bool Knows(uint baseId)
    {
        if (!this.modules.TryGetValue(baseId, out var known))
        {
            // It may be loaded later.
            if (!this.IsAvailable)
                return false;
            this.modules[baseId] = known = Ipc.Ask(() => this.hasModule.InvokeFunc(baseId), false);
        }

        return known;
    }

    public void Start(JobRole role, Configuration config)
    {
        this.mayMove = true;
        this.wanted = (role, config);
        this.Begin(role, config);
    }

    /// <summary>To be called all the time in a duty. Starts again when it wasn't there yet or was gone.</summary>
    public void Update()
    {
        if (this.wanted is not { } start)
            return;
        if (!this.IsAvailable)
            this.wasGone = true;
        else if (DateTime.UtcNow - this.startedAt > StartAgain && (this.wasGone || !this.isOn || this.IsSwitchedOff()))
            this.Begin(start.Role, start.Config);
    }

    /// <summary>It drops every preset after a defeat, and nothing would be dodged for the rest of the duty. One that the player chose stays.</summary>
    private bool IsSwitchedOff()
    {
        this.startedAt = DateTime.UtcNow;
        // The other call only names a preset when there is exactly one.
        return this.allActive.HasFunction ? Ipc.Ask(this.allActive.InvokeFunc, [PresetName]).Count == 0 : string.IsNullOrEmpty(Ipc.Ask(this.active.InvokeFunc, PresetName));
    }

    private void Begin(JobRole role, Configuration config)
    {
        this.startedAt = DateTime.UtcNow;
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
        this.isOn = this.isMoving = true;
        this.wasGone = false;
        this.isClose = false;
        this.Keep(UsualRange(role, config));
        this.usesAvarice = role == JobRole.Melee && config.UseAvarice && Ipc.IsLoaded("Avarice");
        this.positional = "Any";
        this.Stand(role == JobRole.Melee && config.KeepBehind && !this.usesAvarice ? "Rear" : "Any");
    }

    private static float UsualRange(JobRole role, Configuration config) => role is JobRole.Ranged or JobRole.Healer ? config.FarRange : config.MeleeRange;

    private void Keep(float range) =>
        Ipc.Ask(() => this.set.InvokeFunc(PresetName, Distance, "range", range.ToString("0.#", CultureInfo.InvariantCulture)), false);

    /// <summary>Steps closer to a group, because the attacks of some jobs start at the character. To be called all the time.</summary>
    public void UpdateRange(int enemies)
    {
        if (!this.isOn || this.wanted is not { } start)
            return;
        var close = enemies >= Group ? JobGroups.GroupRange(Game.Player.JobId, Game.Player.Level) : null;
        if (close is null == !this.isClose)
            return;
        this.isClose = close is not null;
        var usual = UsualRange(start.Role, start.Config);
        this.Keep(Math.Min(close ?? usual, usual));
    }

    /// <summary>Asks Avarice where the next attack wants the character to stand. To be called all the time in a fight.</summary>
    public void UpdatePositional()
    {
        if (!this.isOn || !this.usesAvarice)
            return;
        if (this.avarice is null && !Svc.PluginInterface.TryGetData(AvariceData, out this.avarice))
            return;
        this.Stand((this.avarice.Length > 1 ? this.avarice[1] : 0) switch
        {
            1 => "Rear",
            2 => "Flank",
            _ => "Any",
        });
    }

    private void Stand(string where)
    {
        if (where != this.positional && Ipc.Ask(() => this.set.InvokeFunc(PresetName, Positional, "Positional", where), false))
            this.positional = where;
    }

    /// <summary>What it knows about one boss, by the name it has there. Comes back on when the duty is over.</summary>
    public void SetModule(string name, bool on)
    {
        if (this.disable.HasFunction && (on ? this.disabled.Remove(name) : this.disabled.Add(name)))
            Ipc.Ask(() => this.disable.InvokeFunc(name, !on), false);
    }

    public bool MayMove => this.isOn && this.mayMove;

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
        if (this.avarice is not null)
        {
            this.avarice = null;
            Svc.PluginInterface.RelinquishData(AvariceData);
        }

        this.wanted = null;
        this.wasGone = false;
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
