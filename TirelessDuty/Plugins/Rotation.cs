using Dalamud.Plugin.Ipc;
using TirelessDuty.Game;

namespace TirelessDuty.Plugins;

/// <summary>Fights with Wrath Combo or Rotation Solver.</summary>
internal sealed class Rotation(Configuration config) : IDisposable
{
    private const string WrathName = "WrathCombo";
    private const string SolverName = "RotationSolver";

    /// <summary>Numbers of Wrath Combo's options.</summary>
    private const int InCombatOnly = 0;
    private const int Targets = 1;
    private const int Healing = 2;
    private const int AutoRez = 9;
    private const int AutoCleanse = 11;
    private const int IncludeNpcs = 12;

    private readonly ICallGateSubscriber<bool> wrathReady = Svc.PluginInterface.GetIpcSubscriber<bool>("WrathCombo.IPCReady");
    private readonly ICallGateSubscriber<string, string, Guid?> register = Svc.PluginInterface.GetIpcSubscriber<string, string, Guid?>("WrathCombo.RegisterForLease");
    private readonly ICallGateSubscriber<Guid, bool, int> setState = Svc.PluginInterface.GetIpcSubscriber<Guid, bool, int>("WrathCombo.SetAutoRotationState");
    private readonly ICallGateSubscriber<Guid, int> setJobReady = Svc.PluginInterface.GetIpcSubscriber<Guid, int>("WrathCombo.SetCurrentJobAutoRotationReady");
    private readonly ICallGateSubscriber<Guid, object, object, int> setOption = Svc.PluginInterface.GetIpcSubscriber<Guid, object, object, int>("WrathCombo.SetAutoRotationConfigState");
    private readonly ICallGateSubscriber<Guid, object> release = Svc.PluginInterface.GetIpcSubscriber<Guid, object>("WrathCombo.ReleaseControl");

    /// <summary>Wrath Combo's number for whoever has the least health now.</summary>
    private const int LowestCurrentHealth = 2;

    private RotationChoice used = RotationChoice.None;
    private Guid? lease;
    private bool isLed;

    /// <summary>What fights, as it is set up and installed now.</summary>
    public RotationChoice Choice => config.Rotation switch
    {
        RotationChoice.Automatic => Ipc.IsLoaded(WrathName) ? RotationChoice.WrathCombo : Ipc.IsLoaded(SolverName) ? RotationChoice.RotationSolver : RotationChoice.None,
        var choice => choice,
    };

    public string? FindProblem() => this.Choice switch
    {
        RotationChoice.WrathCombo when !Ipc.IsLoaded(WrathName) => "Wrath Combo isn't installed or switched off.",
        RotationChoice.RotationSolver when !Ipc.IsLoaded(SolverName) => "Rotation Solver isn't installed or switched off.",
        RotationChoice.None when config.Rotation == RotationChoice.Automatic => "Neither Wrath Combo nor Rotation Solver is installed, so you have to fight yourself.",
        _ => null,
    };

    /// <param name="isLed">The target is chosen here, and isn't changed by whoever fights.</param>
    public void Start(bool isLed = false)
    {
        this.used = this.Choice;
        this.isLed = isLed;
        if (this.used == RotationChoice.WrathCombo && !this.StartWrath())
        {
            Chat.Complain("Wrath Combo didn't let Tireless Duty fight. Look at its own settings.");
            this.used = RotationChoice.None;
        }

        this.Set(true);
    }

    public void Set(bool on)
    {
        switch (this.used)
        {
            case RotationChoice.WrathCombo when this.lease is { } id:
                Ipc.Ask(() => this.setState.InvokeFunc(id, on), 0);
                break;
            case RotationChoice.RotationSolver:
                Svc.Commands.ProcessCommand(on ? this.isLed ? "/rotation Manual" : "/rotation Auto" + this.NameForSolver() : "/rotation Off");
                break;
        }
    }

    public void Stop()
    {
        if (this.used == RotationChoice.RotationSolver)
            this.Set(false);
        if (this.lease is { } id)
            Ipc.Tell(() => this.release.InvokeAction(id));
        this.lease = null;
        this.used = RotationChoice.None;
    }

    public void Dispose() => this.Stop();

    private Targeting Targeting => this.isLed ? Targeting.Mine : Game.Player.Role == Core.JobRole.Tank ? config.TankTargets : config.OtherTargets;

    private string NameForSolver() => this.Targeting switch
    {
        Targeting.HighestMax => " HighMaxHP",
        Targeting.LowestMax => " LowMaxHP",
        Targeting.HighestCurrent => " HighHP",
        Targeting.LowestCurrent => " LowHP",
        Targeting.Nearest => " Nearest",
        Targeting.Furthest => " Farthest",
        _ => "",
    };

    private bool StartWrath()
    {
        if (!Ipc.Ask(this.wrathReady.InvokeFunc, false))
            return false;
        this.lease ??= Ipc.Ask(() => this.register.InvokeFunc(Svc.PluginInterface.InternalName, "Tireless Duty"), null);
        if (this.lease is not { } id)
            return false;

        Ipc.Ask(() => this.setJobReady.InvokeFunc(id), 0);
        // It never starts a fight by itself: whoever leads does.
        foreach (var option in (int[])[InCombatOnly, AutoRez, AutoCleanse, IncludeNpcs])
            Ipc.Ask(() => this.setOption.InvokeFunc(id, option, true), 0);
        Ipc.Ask(() => this.setOption.InvokeFunc(id, Healing, LowestCurrentHealth), 0);
        Ipc.Ask(() => this.setOption.InvokeFunc(id, Targets, (int)this.Targeting), 0);
        return true;
    }
}
