using System.Numerics;

namespace TirelessDuty.Core;

public enum WalkState
{
    Walking,
    Arrived,
    Failed,
}

/// <summary>What a path can make the character do. Every method is asked again until it is done.</summary>
public interface IPathActions
{
    WalkState WalkTo(Vector3 point, float within);

    void StopWalking();

    /// <summary>Walks up to the closest of these objects and uses it. Returns false when none can be used.</summary>
    bool Interact(IReadOnlyList<uint> baseIds);

    /// <summary>Opens a closed coffer close by. Returns false when there is none.</summary>
    bool OpenCoffer();

    /// <summary>Walks up to the closest enemy and attacks it. Returns false when there is none.</summary>
    bool Engage(float radius);

    void Target(uint baseId);

    void SetRotation(bool on);

    void SetDodging(bool on);

    void WalkForward(bool on);

    void Jump();

    void SendCommand(string command);

    /// <summary>Returns false while the question isn't there.</summary>
    bool AnswerYesNo(bool yes);

    /// <summary>Returns false while the list isn't there.</summary>
    bool PickOption(int index);
}

public enum RunnerState
{
    Running,
    Done,
    Stuck,
}

/// <summary>Plays a path. Has no idea of the game, so all of it can be tested.</summary>
public sealed class PathRunner(PathCursor cursor)
{
    /// <summary>The objects at the entrance that lead back to where a party was defeated.</summary>
    private static readonly uint[] Shortcuts = [2000700, 2000789];

    private static readonly TimeSpan StepLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortcutLimit = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan WalkPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CalmAfterBoss = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NoBoss = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CofferLimit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan InteractLimit = TimeSpan.FromSeconds(20);
    private const int WalkTries = 4;

    /// <summary>Someone who is this far from where they died was sent back to the entrance.</summary>
    private const float SentBack = 30;

    private DateTime last;
    private TimeSpan spent;
    private TimeSpan acting;
    private bool walked;
    private int walkFailures;
    private DateTime walkAgain;
    private bool stopsForCombat = true;
    private bool sawBoss;
    private TimeSpan calm;
    private bool busy;
    private bool forward;
    private bool acted;
    private Vector3? diedAt;
    private TimeSpan? shortcut;

    public int Index => cursor.Index;

    public PathStep? Step { get; private set; }

    public string? Problem { get; private set; }

    public int Deaths { get; private set; }

    /// <param name="mayWalk">False while the party has to catch up.</param>
    public RunnerState Update(DateTime now, IPathWorld world, IPathActions actions, bool mayWalk = true)
    {
        if (this.Problem is not null)
            return RunnerState.Stuck;

        // After a loading screen the time doesn't jump.
        var passed = this.last == default ? TimeSpan.Zero : now - this.last;
        passed = passed < TimeSpan.Zero ? TimeSpan.Zero : passed > TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : passed;
        this.last = now;

        if (this.WasDead(world, actions))
            return RunnerState.Running;

        this.Step = cursor.Arrive(world);
        if (this.Step is not { } step)
        {
            this.Release(actions);
            return RunnerState.Done;
        }

        if (this.shortcut is { } used)
        {
            this.shortcut = used + passed;
            if (used < ShortcutLimit && !world.InCombat && (!world.IsReady || actions.Interact(Shortcuts)))
                return RunnerState.Running;
            this.shortcut = null;
        }

        if (step.While?.Holds(world) == false)
            return this.Next(actions);

        if (world.InCombat && this.stopsForCombat && step.Kind is not (StepKind.Boss or StepKind.WaitFor or StepKind.StopForCombat or
                StepKind.Rotation or StepKind.Dodging or StepKind.Command or StepKind.Attack or StepKind.Target))
        {
            this.Release(actions);
            this.walkFailures = 0;
            return RunnerState.Running;
        }

        if (!world.InCombat)
            this.spent += passed;
        if (this.spent > StepLimit)
            return this.Fail(actions, $"Step {cursor.Index} took too long.");

        if (!this.walked && step.Kind != StepKind.Boss)
        {
            if (this.Walk(now, step, world, actions, mayWalk) is { } state)
                return state;
        }

        this.acting += passed;
        if (!this.Act(step, world, actions, passed, mayWalk, now, out var stuck))
            return stuck ?? RunnerState.Running;

        if (step.Kind == StepKind.GoToStep)
        {
            if (!cursor.Jump(step.Arg(0)))
                return this.Fail(actions, $"Step {cursor.Index} leads nowhere.");
            this.Reset(actions);
            return RunnerState.Running;
        }

        if (step.Kind != StepKind.WaitFor && step.Until?.Holds(world) == false)
        {
            // Starts over, but the time limit goes on.
            var kept = this.spent;
            this.Reset(actions);
            this.spent = kept;
            return RunnerState.Running;
        }

        return this.Next(actions);
    }

    /// <summary>Starts at the step closest to a character who is already inside.</summary>
    public void StartNear(Vector3 position)
    {
        var steps = cursor.Path.Steps;
        var closest = 0;
        var best = float.MaxValue;
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].At is not { } at || Vector3.Distance(at, position) is var distance && distance >= best)
                continue;
            (closest, best) = (i, distance);
        }

        // Settings before it still count.
        for (var i = 0; i < closest; i++)
        {
            if (steps[i].Kind == StepKind.StopForCombat)
                this.stopsForCombat = steps[i].IsOn;
        }

        cursor.Jump(closest.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public void Release(IPathActions actions)
    {
        actions.StopWalking();
        if (!this.forward)
            return;
        actions.WalkForward(false);
        this.forward = false;
    }

    private bool WasDead(IPathWorld world, IPathActions actions)
    {
        if (world.IsDead)
        {
            if (this.diedAt is null)
            {
                this.Deaths++;
                this.Release(actions);
            }

            this.diedAt ??= world.Position;
            return true;
        }

        if (this.diedAt is not { } place)
            return false;
        if (!world.IsReady)
            return true;

        this.diedAt = null;
        if (Vector3.Distance(place, world.Position) < SentBack)
            return false;

        cursor.ReturnFromDeath();
        this.Reset(actions);
        this.shortcut = TimeSpan.Zero;
        return true;
    }

    private RunnerState? Walk(DateTime now, PathStep step, IPathWorld world, IPathActions actions, bool mayWalk)
    {
        if (step.At is not { } at)
        {
            this.walked = true;
            return null;
        }

        if (!mayWalk || !world.IsReady)
        {
            // Without this the walk goes on while the party is behind.
            if (!mayWalk)
                actions.StopWalking();
            return RunnerState.Running;
        }

        if (now < this.walkAgain)
            return RunnerState.Running;

        switch (actions.WalkTo(at, step.Kind is StepKind.Interact or StepKind.Treasure ? 2 : 1))
        {
            case WalkState.Arrived:
                this.walked = true;
                this.walkFailures = 0;
                return null;
            case WalkState.Failed:
                this.walkAgain = now + WalkPause;
                return ++this.walkFailures >= WalkTries ? this.Fail(actions, $"There is no way to step {cursor.Index}.") : RunnerState.Running;
            default:
                return RunnerState.Running;
        }
    }

    /// <summary>Returns true when the step is done.</summary>
    private bool Act(PathStep step, IPathWorld world, IPathActions actions, TimeSpan passed, bool mayWalk, DateTime now, out RunnerState? stuck)
    {
        stuck = null;
        switch (step.Kind)
        {
            case StepKind.Wait:
                return this.acting >= TimeSpan.FromMilliseconds(step.Number(0));

            case StepKind.WaitFor:
                return step.Until?.Holds(world) != false;

            case StepKind.StopForCombat:
                this.stopsForCombat = step.IsOn;
                return true;

            case StepKind.Rotation:
                actions.SetRotation(step.IsOn);
                return true;

            case StepKind.Dodging:
                actions.SetDodging(step.IsOn);
                return true;

            case StepKind.Command:
                if (step.Arg(0) is { } command && PathCommands.IsAllowed(command))
                    actions.SendCommand(command);
                return true;

            case StepKind.Target:
                if (uint.TryParse(step.Arg(0), out var target))
                    actions.Target(target);
                return true;

            case StepKind.Interact:
                return this.Interact(step, world, actions);

            case StepKind.Treasure:
                return !world.IsReady ? this.acting >= CofferLimit : !actions.OpenCoffer() || this.acting >= CofferLimit;

            case StepKind.AnswerYesNo:
                return actions.AnswerYesNo(step.IsOn) || this.acting >= InteractLimit;

            case StepKind.PickOption:
                return actions.PickOption(step.Number(0)) || this.acting >= InteractLimit;

            case StepKind.Jump:
                if (!this.acted)
                {
                    this.acted = true;
                    actions.Jump();
                }

                return this.acting >= TimeSpan.FromMilliseconds(Math.Max(step.Number(0), 500));

            case StepKind.WalkForward:
                if (this.acting >= TimeSpan.FromMilliseconds(step.Number(0)))
                {
                    this.Release(actions);
                    return true;
                }

                if (!this.forward && world.IsReady)
                {
                    this.forward = true;
                    actions.WalkForward(true);
                }

                return false;

            case StepKind.Attack:
                return world.InCombat || !actions.Engage(25) || this.acting >= TimeSpan.FromMilliseconds(step.Number(10000));

            case StepKind.KillInRange:
                var range = float.TryParse(step.Arg(0), System.Globalization.CultureInfo.InvariantCulture, out var radius) ? radius : 15;
                return !world.InCombat && !actions.Engage(range);

            case StepKind.Boss:
                return this.Boss(step, world, actions, passed, mayWalk, now, out stuck);

            case StepKind.Unsupported:
                stuck = this.Fail(actions, $"Step {cursor.Index} needs \"{step.Arg(0)}\", which Tireless Duty can't do.");
                return false;

            default:
                return true;
        }
    }

    private bool Interact(PathStep step, IPathWorld world, IPathActions actions)
    {
        uint[] ids = [.. step.Args.Select(x => uint.TryParse(x, out var id) ? id : 0).Where(x => x > 0)];
        if (!world.IsReady)
        {
            // A cast, a talk, a cutscene or a loading screen: it worked. Only a question still has to be answered.
            this.busy = true;
            actions.AnswerYesNo(true);
            return false;
        }

        if (this.busy)
            return true;
        return !actions.Interact(ids) && this.acting >= TimeSpan.FromSeconds(3) || this.acting >= InteractLimit;
    }

    private bool Boss(PathStep step, IPathWorld world, IPathActions actions, TimeSpan passed, bool mayWalk, DateTime now, out RunnerState? stuck)
    {
        stuck = null;
        if (world.InCombat)
        {
            this.sawBoss |= world.InBossFight;
            this.calm = TimeSpan.Zero;
            this.Release(actions);
            return false;
        }

        if (this.sawBoss)
        {
            this.calm += passed;
            return this.calm >= CalmAfterBoss;
        }

        if (!this.walked)
        {
            stuck = this.Walk(now, step, world, actions, mayWalk);
            if (stuck is not null)
                return false;
        }

        if (!world.IsReady || !mayWalk)
            return false;
        if (actions.Engage(50))
        {
            this.calm = TimeSpan.Zero;
            return false;
        }

        // The boss may take a moment to show up, or is already gone.
        this.calm += passed;
        return this.calm >= NoBoss;
    }

    private RunnerState Next(IPathActions actions)
    {
        cursor.Advance();
        this.Reset(actions);
        return RunnerState.Running;
    }

    private void Reset(IPathActions actions)
    {
        if (this.forward)
            this.Release(actions);
        this.spent = this.acting = this.calm = TimeSpan.Zero;
        this.walked = this.sawBoss = this.busy = this.acted = false;
        this.walkFailures = 0;
        this.walkAgain = default;
    }

    private RunnerState Fail(IPathActions actions, string problem)
    {
        this.Release(actions);
        this.Problem = problem;
        return RunnerState.Stuck;
    }
}
