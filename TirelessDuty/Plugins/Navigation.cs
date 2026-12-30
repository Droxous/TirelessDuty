using System.Numerics;
using Dalamud.Plugin.Ipc;
using TirelessDuty.Core;
using MeshStatus = (uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress);

namespace TirelessDuty.Plugins;

/// <summary>Walks with Tireless Navigation. It answers under the name of the plugin it comes from.</summary>
internal sealed class Navigation : IDisposable
{
    public const string PluginName = "TirelessNavigation";
    private const string Prefix = "MappingTheRealm.";

    /// <summary>For the way through the world everything else is as the player set it up there.</summary>
    private static readonly MovementOptions World = new() { StayInZone = null, UseMount = null, UseFlight = null, UseJumps = null, LandAndDismount = true };

    /// <summary>Its own options that matter in a duty. They are matched by name.</summary>
    private sealed record MovementOptions
    {
        public bool? ReplaceOwnRoute { get; init; } = true;

        public bool? StayInZone { get; init; } = true;

        public bool? UseMount { get; init; } = false;

        public bool? UseFlight { get; init; } = false;

        /// <summary>A jump that is missed in a duty costs more than the way around.</summary>
        public bool? UseJumps { get; init; } = false;

        public bool? LandAndDismount { get; init; }

        public bool? EnterHouse { get; init; }
    }

    private readonly ICallGateSubscriber<bool> isReady = Gate<bool>("IsReady");
    private readonly ICallGateSubscriber<bool> isOwn = Gate<bool>("IsPathingForCaller");
    private readonly ICallGateSubscriber<bool> isPathing = Gate<bool>("IsPathing");
    private readonly ICallGateSubscriber<MeshStatus> mesh = Gate<MeshStatus>("GetMeshStatus");
    private readonly ICallGateSubscriber<(string Code, string Message, string Report)> failure = Gate<(string, string, string)>("GetLastRouteFailure");
    private readonly ICallGateSubscriber<object> stop = Gate<object>("Stop");
    private readonly ICallGateSubscriber<Vector3, bool, MovementOptions?, Task> move =
        Svc.PluginInterface.GetIpcSubscriber<Vector3, bool, MovementOptions?, Task>(Prefix + "MoveToWithOptions");
    private readonly ICallGateSubscriber<Vector3[], bool, Task> along = Svc.PluginInterface.GetIpcSubscriber<Vector3[], bool, Task>(Prefix + "MoveAlongPath");
    private readonly ICallGateSubscriber<ulong, float, float, bool, MovementOptions?, Task> follow =
        Svc.PluginInterface.GetIpcSubscriber<ulong, float, float, bool, MovementOptions?, Task>(Prefix + "FollowObject");

    private readonly ICallGateSubscriber<uint, MovementOptions?, Task> toTerritory =
        Svc.PluginInterface.GetIpcSubscriber<uint, MovementOptions?, Task>(Prefix + "PathToTerritory");
    private readonly ICallGateSubscriber<uint, Vector3, MovementOptions?, Task> toPoint =
        Svc.PluginInterface.GetIpcSubscriber<uint, Vector3, MovementOptions?, Task>(Prefix + "PathTo");
    private readonly ICallGateSubscriber<uint, Vector3, uint, float, MovementOptions?, Task> toObject =
        Svc.PluginInterface.GetIpcSubscriber<uint, Vector3, uint, float, MovementOptions?, Task>(Prefix + "PathToInteractable");
    private readonly ICallGateSubscriber<uint, MovementOptions?, Task> toNpc =
        Svc.PluginInterface.GetIpcSubscriber<uint, MovementOptions?, Task>(Prefix + "PathToEnpc");
    private readonly ICallGateSubscriber<uint[], MovementOptions?, Task> toNearest =
        Svc.PluginInterface.GetIpcSubscriber<uint[], MovementOptions?, Task>(Prefix + "PathToNearestInteractable");
    private readonly ICallGateSubscriber<MovementOptions?, Task> toMender =
        Svc.PluginInterface.GetIpcSubscriber<MovementOptions?, Task>(Prefix + "PathToNearestMender");
    private readonly ICallGateSubscriber<uint, int, int, MovementOptions?, Task> toPlot =
        Svc.PluginInterface.GetIpcSubscriber<uint, int, int, MovementOptions?, Task>(Prefix + "PathToHousingPlot");
    private readonly ICallGateSubscriber<uint, int, bool, int, MovementOptions?, Task> toApartment =
        Svc.PluginInterface.GetIpcSubscriber<uint, int, bool, int, MovementOptions?, Task>(Prefix + "PathToApartment");

    private Task? route;
    private Vector3? goal;
    private ulong followed;
    private DateTime followAgain;

    public bool IsReady => Ipc.Ask(this.isReady.InvokeFunc, false);

    public bool IsWalking => this.route is { IsCompleted: false };

    public string? LastFailure { get; private set; }

    /// <summary>Why nothing can be walked now, or null.</summary>
    public string? FindProblem()
    {
        if (!Ipc.IsLoaded(PluginName) && !Ipc.IsLoaded("MappingTheRealm"))
            return "Tireless Navigation isn't installed or switched off. Tireless Duty can't walk without it.";
        return this.isReady.HasFunction ? null : "Tireless Navigation doesn't answer. Update it.";
    }

    /// <summary>The state of the map of this duty, while it isn't ready.</summary>
    public string? MapStatus()
    {
        var status = Ipc.Ask(this.mesh.InvokeFunc, default);
        if (status.GroundReady)
            return null;
        return status is { IsBuilding: true, Progress: > 0 } ? $"Tireless Navigation is building the map ({status.Progress:P0})" : "Waiting for Tireless Navigation's map";
    }

    public WalkState WalkTo(Vector3 point, float within)
    {
        var here = Game.Player.Position;
        if (IsNear(here, point, within))
        {
            this.Stop();
            return WalkState.Arrived;
        }

        if (this.goal == point && this.route is { } running)
        {
            if (!running.IsCompleted)
                return WalkState.Walking;
            this.Forget();
            // It may stop a little earlier than asked, for example at a wall.
            if (running.IsCompletedSuccessfully && IsNear(here, point, within + 2.5f))
                return WalkState.Arrived;
            this.LastFailure = running.Exception?.GetBaseException().Message ?? "The way ended too early.";
            return WalkState.Failed;
        }

        // The map loads for a while after entering, which isn't a failure.
        if (!this.IsReady || this.MapStatus() is not null)
            return WalkState.Walking;

        this.Start(() => this.move.InvokeFunc(point, false, new MovementOptions()));
        this.goal = point;
        return this.route is null ? WalkState.Failed : WalkState.Walking;
    }

    /// <summary>In a straight line, without looking at the map.</summary>
    public WalkState WalkStraight(Vector3 point)
    {
        if (IsNear(Game.Player.Position, point, 0.5f))
            return WalkState.Arrived;
        if (this.goal == point && this.route is { } running)
            return running.IsCompleted ? WalkState.Failed : WalkState.Walking;
        if (!this.IsReady)
            return WalkState.Walking;
        this.Start(() => this.along.InvokeFunc([point], false));
        this.goal = point;
        return this.route is null ? WalkState.Failed : WalkState.Walking;
    }

    /// <summary>Stays with someone until told otherwise.</summary>
    public void Follow(ulong id, float min, float max)
    {
        if (this.followed == id && this.IsWalking || DateTime.UtcNow < this.followAgain || !this.IsReady || this.MapStatus() is not null)
            return;
        // When it ends by itself something is wrong, and it isn't asked for again on every frame.
        this.followAgain = DateTime.UtcNow.AddSeconds(1.5);
        this.Start(() => this.follow.InvokeFunc(id, min, max, false, new MovementOptions()));
        this.followed = id;
    }

    /// <summary>Ways through the world, with teleports. <see cref="IsWalking"/> tells when they are over, <see cref="TripProblem"/> how.</summary>
    public void TravelTo(uint territory) => this.Start(() => this.toTerritory.InvokeFunc(territory, World));

    public void TravelTo(uint territory, Vector3 point) => this.Start(() => this.toPoint.InvokeFunc(territory, point, World));

    public void TravelTo(uint territory, Vector3 point, uint baseId, float within) =>
        this.Start(() => this.toObject.InvokeFunc(territory, point, baseId, within, World));

    public void TravelToNpc(uint baseId) => this.Start(() => this.toNpc.InvokeFunc(baseId, World));

    public void TravelToNearest(uint[] baseIds) => this.Start(() => this.toNearest.InvokeFunc(baseIds, World));

    public void TravelToMender() => this.Start(() => this.toMender.InvokeFunc(World));

    /// <param name="ward">Counts from 1, and so does the plot.</param>
    public void TravelIntoHouse(uint territory, int ward, int plot) =>
        this.Start(() => this.toPlot.InvokeFunc(territory, ward, plot, World with { EnterHouse = true }));

    public void TravelIntoApartment(uint territory, int ward, bool subdivision, int room) =>
        this.Start(() => this.toApartment.InvokeFunc(territory, ward, subdivision, room, World));

    /// <summary>Why the last way through the world didn't work, or null.</summary>
    public string? TripProblem =>
        this.route is null ? "Tireless Navigation doesn't answer." :
        this.route.IsCompletedSuccessfully ? null :
        this.route.IsCanceled ? "The way was stopped." : this.route.Exception?.GetBaseException().Message ?? "The way isn't over yet.";

    /// <summary>Only ever stops what was started from here.</summary>
    public void Stop()
    {
        if (this.route is null)
            return;
        if (this.IsWalking && Ipc.Ask(this.isOwn.InvokeFunc, true))
            Ipc.Tell(this.stop.InvokeAction);
        this.Forget();
    }

    /// <summary>Another plugin or the player walks somewhere with it.</summary>
    public bool IsUsedByOthers => Ipc.Ask(this.isPathing.InvokeFunc, false) && !Ipc.Ask(this.isOwn.InvokeFunc, false);

    /// <summary>Its map of this place must be wrong. Until the new one is there <see cref="MapStatus"/> tells so.</summary>
    public void RebuildMap() => Svc.Commands.ProcessCommand("/tln rebuild ground");

    /// <summary>Whether the camera looks where the character walks.</summary>
    public void TurnCamera(bool on) => Svc.Commands.ProcessCommand(on ? "/tln aligncamera on" : "/tln aligncamera off");

    public string DescribeFailure()
    {
        var last = Ipc.Ask(this.failure.InvokeFunc, default);
        return string.IsNullOrEmpty(last.Message) ? this.LastFailure ?? "" : last.Message;
    }

    public void Dispose() => this.Stop();

    private static ICallGateSubscriber<T> Gate<T>(string name) => Svc.PluginInterface.GetIpcSubscriber<T>(Prefix + name);

    private static bool IsNear(Vector3 a, Vector3 b, float within) =>
        Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z)) <= within && Math.Abs(a.Y - b.Y) <= 4;

    private void Start(Func<Task> call)
    {
        this.Forget();
        this.route = Ipc.Ask<Task?>(call, null);
        // Someone has to look at the exception of a route that nobody asks about anymore.
        this.route?.ContinueWith(x => _ = x.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }

    private void Forget()
    {
        this.route = null;
        this.goal = null;
        this.followed = 0;
    }
}
