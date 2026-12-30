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

    /// <summary>Its own options that matter in a duty. They are matched by name.</summary>
    private sealed record MovementOptions
    {
        public bool? ReplaceOwnRoute { get; init; } = true;

        public bool? StayInZone { get; init; } = true;

        public bool? UseMount { get; init; } = false;

        public bool? UseFlight { get; init; } = false;

        /// <summary>A jump that is missed in a duty costs more than the way around.</summary>
        public bool? UseJumps { get; init; } = false;
    }

    private readonly ICallGateSubscriber<bool> isReady = Gate<bool>("IsReady");
    private readonly ICallGateSubscriber<bool> isOwn = Gate<bool>("IsPathingForCaller");
    private readonly ICallGateSubscriber<bool> isPathing = Gate<bool>("IsPathing");
    private readonly ICallGateSubscriber<MeshStatus> mesh = Gate<MeshStatus>("GetMeshStatus");
    private readonly ICallGateSubscriber<(string Code, string Message, string Report)> failure = Gate<(string, string, string)>("GetLastRouteFailure");
    private readonly ICallGateSubscriber<object> stop = Gate<object>("Stop");
    private readonly ICallGateSubscriber<Vector3, bool, MovementOptions?, Task> move =
        Svc.PluginInterface.GetIpcSubscriber<Vector3, bool, MovementOptions?, Task>(Prefix + "MoveToWithOptions");
    private readonly ICallGateSubscriber<ulong, float, float, bool, MovementOptions?, Task> follow =
        Svc.PluginInterface.GetIpcSubscriber<ulong, float, float, bool, MovementOptions?, Task>(Prefix + "FollowObject");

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
