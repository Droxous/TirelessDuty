using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Plugins;

/// <summary>Fights with Tireless Combat, Wrath Combo or Rotation Solver.</summary>
internal sealed class Rotation(Configuration config) : IDisposable
{
    private const string TirelessName = "TirelessCombat";
    private const string WrathName = "WrathCombo";
    private const string SolverName = "RotationSolver";

    /// <summary>Often enough to notice that control was lost, for example after a change of the job.</summary>
    private static readonly TimeSpan KeepEvery = TimeSpan.FromSeconds(2);

    /// <summary>It may still be starting, so nobody is told before that.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(12);

    private readonly ComboLease tireless = new(new ComboCalls(TirelessName));
    private readonly ComboLease wrath = new(new ComboCalls(WrathName));

    private RotationChoice used = RotationChoice.None;
    private DateTime keptAt;
    private bool isLed;
    private bool isStarted;
    private bool isOn;

    /// <summary>When it didn't get control, until the player was told.</summary>
    private DateTime? refusedAt;

    /// <summary>What fights, as it is set up and installed now.</summary>
    public RotationChoice Choice => config.Rotation switch
    {
        RotationChoice.Automatic => Ipc.IsLoaded(TirelessName) ? RotationChoice.TirelessCombat : Ipc.IsLoaded(WrathName) ? RotationChoice.WrathCombo : Ipc.IsLoaded(SolverName) ? RotationChoice.RotationSolver : RotationChoice.None,
        var choice => choice,
    };

    public string? FindProblem() => this.Choice switch
    {
        RotationChoice.TirelessCombat when !Ipc.IsLoaded(TirelessName) => "Tireless Combat isn't installed or switched off.",
        RotationChoice.WrathCombo when !Ipc.IsLoaded(WrathName) => "Wrath Combo isn't installed or switched off.",
        RotationChoice.RotationSolver when !Ipc.IsLoaded(SolverName) => "Rotation Solver isn't installed or switched off.",
        RotationChoice.None when config.Rotation == RotationChoice.Automatic => "Tireless Combat isn't installed, so you have to fight yourself. Wrath Combo and Rotation Solver work too.",
        _ => null,
    };

    /// <param name="isLed">The target is chosen here, and isn't changed by whoever fights.</param>
    public void Start(bool isLed = false)
    {
        this.used = this.Choice;
        this.isLed = isLed;
        this.keptAt = DateTime.UtcNow;
        this.isStarted = this.isOn = true;
        this.refusedAt = null;
        if (this.used == RotationChoice.RotationSolver)
            this.Set(true);
        else if (this.Lease is { } lease && !lease.Start((int)this.Targeting))
            this.refusedAt = DateTime.UtcNow;
    }

    public void Set(bool on)
    {
        this.isOn = on;
        this.Lease?.Set(on);
        if (this.used == RotationChoice.RotationSolver)
            Svc.Commands.ProcessCommand(on ? this.isLed ? "/rotation Manual" : "/rotation Auto" + this.NameForSolver() : "/rotation Off");
    }

    /// <summary>On every frame of a duty.</summary>
    public void Update()
    {
        if (!this.isStarted || DateTime.UtcNow - this.keptAt < KeepEvery)
            return;
        this.keptAt = DateTime.UtcNow;
        if (this.used == RotationChoice.None && this.Choice != RotationChoice.None)
        {
            // It was still off when the duty began.
            var on = this.isOn;
            this.Start(this.isLed);
            if (!on)
                this.Set(false);
        }

        if (this.Lease is not { } lease)
            return;
        lease.Keep();
        if (lease.IsHeld)
            this.refusedAt = null;
        if (this.refusedAt is not { } refused || DateTime.UtcNow - refused < Patience)
            return;
        this.refusedAt = null;
        Chat.Complain(this.used == RotationChoice.TirelessCombat
            ? "Tireless Combat didn't let Tireless Duty fight. Look at its own settings."
            : "Wrath Combo didn't let Tireless Duty fight. Look at its own settings.");
    }

    public void Stop()
    {
        if (this.used == RotationChoice.RotationSolver)
            this.Set(false);
        this.tireless.Stop();
        this.wrath.Stop();
        this.used = RotationChoice.None;
        this.isStarted = false;
        this.refusedAt = null;
    }

    public void Dispose() => this.Stop();

    private ComboLease? Lease => this.used switch
    {
        RotationChoice.TirelessCombat => this.tireless,
        RotationChoice.WrathCombo => this.wrath,
        _ => null,
    };

    private Targeting Targeting => this.isLed ? Targeting.Mine : Player.Role == JobRole.Tank ? config.TankTargets : config.OtherTargets;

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

    /// <summary>A call that fails counts as refused, but never as lost control.</summary>
    private sealed class ComboCalls(string plugin) : IComboCalls
    {
        private const int Failed = -1;

        private readonly ICallGateSubscriber<bool> ready = Svc.PluginInterface.GetIpcSubscriber<bool>($"{plugin}.IPCReady");
        private readonly ICallGateSubscriber<string, string, Guid?> register = Svc.PluginInterface.GetIpcSubscriber<string, string, Guid?>($"{plugin}.RegisterForLease");
        private readonly ICallGateSubscriber<Guid, bool, int> setState = Svc.PluginInterface.GetIpcSubscriber<Guid, bool, int>($"{plugin}.SetAutoRotationState");
        private readonly ICallGateSubscriber<Guid, int> setJobReady = Svc.PluginInterface.GetIpcSubscriber<Guid, int>($"{plugin}.SetCurrentJobAutoRotationReady");
        private readonly ICallGateSubscriber<Guid, object, object, int> setOption = Svc.PluginInterface.GetIpcSubscriber<Guid, object, object, int>($"{plugin}.SetAutoRotationConfigState");
        private readonly ICallGateSubscriber<Guid, object> release = Svc.PluginInterface.GetIpcSubscriber<Guid, object>($"{plugin}.ReleaseControl");

        public bool IsReady() => Ipc.Ask(this.ready.InvokeFunc, false);

        public Guid? Register() => Ipc.Ask(() => this.register.InvokeFunc(Svc.PluginInterface.InternalName, "Tireless Duty"), null);

        public int SetState(Guid lease, bool on) => Ipc.Ask(() => this.setState.InvokeFunc(lease, on), Failed);

        public int SetJobReady(Guid lease) => Ipc.Ask(() => this.setJobReady.InvokeFunc(lease), Failed);

        public int SetOption(Guid lease, int option, object value) => Ipc.Ask(() => this.setOption.InvokeFunc(lease, option, value), Failed);

        public void Release(Guid lease) => Ipc.Tell(() => this.release.InvokeAction(lease));
    }
}
