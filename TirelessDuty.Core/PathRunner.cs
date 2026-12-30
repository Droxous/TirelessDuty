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

    /// <summary>Whether it stands because the way is still being looked for, or a gate has to open first.</summary>
    bool IsSearching { get; }

    void StopWalking();

    /// <summary>Walks up to the closest of these objects and uses it. Returns false when none can be used.</summary>
    bool Interact(IReadOnlyList<uint> baseIds);

    /// <summary>Opens a closed coffer close by. Returns false when there is none.</summary>
    /// <param name="beside">Whether it only counts when the way to it is short, because the path doesn't lead there.</param>
    bool OpenCoffer(float radius, bool beside = false);

    /// <summary>Lets the navigation look at the surroundings again, because its map must be wrong.</summary>
    void RebuildMap();

    /// <summary>Walks up to the closest enemy and attacks it. Returns false when there is none.</summary>
    bool Engage(float radius);

    void Target(uint baseId);

    void SetRotation(bool on);

    void SetDodging(bool on);

    void WalkForward(bool on);

    void Jump();

    void SendCommand(string command);

    /// <summary>Goes on in a dialogue, if there is one.</summary>
    void AdvanceTalk();

    /// <summary>Returns false while the question isn't there.</summary>
    bool AnswerYesNo(bool yes);

    /// <summary>Returns false while the list isn't there.</summary>
    bool PickOption(int index);

    /// <summary>Returns false while there is no reward to answer.</summary>
    bool AnswerReward(bool accept);

    /// <summary>Walks in a straight line, wherever that leads.</summary>
    WalkState WalkStraight(Vector3 point);

    void UseAction(string type, uint id);

    void Face(Vector3 point);

    /// <summary>Returns false while there is no vote.</summary>
    bool Vote(int option);

    void SetBlueSpell(int number, bool on);

    void SetBossModule(string name, bool on);

    /// <summary>Marks the next enemy that isn't targeted yet.</summary>
    void MarkNext(string sign);

    void Shoot(bool on);
}

public enum RunnerState
{
    Running,
    Done,
    Stuck,
}

/// <summary>Plays a path. Has no idea of the game, so all of it can be tested.</summary>
/// <param name="notes">What is known about the path from before. A team does without, since everyone has to go the same way.</param>
public sealed class PathRunner(PathCursor cursor, IPathPace? pace = null, PathNotes? notes = null)
{
    /// <summary>The objects at the entrance that lead back to where a party was defeated.</summary>
    private static readonly uint[] Shortcuts = [2000700, 2000789];

    private static readonly TimeSpan StepLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortcutLimit = TimeSpan.FromSeconds(25);
    /// <summary>The shortcut takes a moment to show up.</summary>
    private static readonly TimeSpan ShortcutShows = TimeSpan.FromSeconds(5);

    /// <summary>The fight that a path waits for may be over already.</summary>
    private static readonly TimeSpan FightLimit = TimeSpan.FromSeconds(10);

    /// <summary>In a fight without anyone to hit it walks on after this.</summary>
    private static readonly TimeSpan NobodyLimit = TimeSpan.FromSeconds(60);

    /// <summary>A boss may be out of reach for a while in the middle of the fight.</summary>
    private static readonly TimeSpan BossGoneLimit = TimeSpan.FromMinutes(3);

    /// <summary>A cutscene may put the character somewhere else, which says nothing about the way.</summary>
    private static readonly TimeSpan CutsceneCounts = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WalkPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CalmAfterBoss = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NoBoss = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CofferLimit = TimeSpan.FromSeconds(30);
    /// <summary>How often something is used again after a hit. Some things can always be used, and then it worked.</summary>
    private const int MostUses = 2;

    private static readonly TimeSpan InteractLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MarkPause = TimeSpan.FromSeconds(0.6);
    private static readonly TimeSpan JumpLimit = TimeSpan.FromSeconds(6);
    private const float CofferReach = 10;
    private const float BossLootReach = 40;
    private const float Stand = 1;
    private const int WalkTries = 4;

    /// <summary>What the game calls it when something throws the character through the air.</summary>
    private const string ForcedJump = "Jumping61";

    /// <summary>The game's code for an action that isn't learned.</summary>
    private const uint NotLearned = 573;

    /// <summary>Stands for what a <see cref="StepKind.Remember"/> found.</summary>
    public const string Remembered = "remembered";

    /// <summary>With less health than this the character has to fight back.</summary>
    private const float Hurt = 0.75f;

    /// <summary>Before a place that was too dangerous the character rests until it has as much health.</summary>
    private const float Rested = 0.9f;
    private const float Close = 1;

    /// <summary>Where a lift or a barrier waits, being close isn't enough.</summary>
    private const float Exactly = 0.3f;

    /// <summary>When the next place is this far away, something has to take the character there.</summary>
    private const float FarApart = 80;

    /// <summary>A straight walk can end above or below its place.</summary>
    private const float Beside = 3;

    /// <summary>After this many tries a straight walk looks at the map after all.</summary>
    private const int StraightTries = 2;

    private const float HealthToPull = 0.6f;
    private const int StepsBeforeBoss = 2;

    /// <summary>For a step that can't be reached.</summary>
    private const float Near = 6;
    private const int SkipsInARow = 4;

    private static readonly TimeSpan RestLimit = TimeSpan.FromSeconds(20);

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
    private bool sawShortcut;
    private Vector3 lastPlace;

    /// <summary>Where it was when the game took it somewhere else.</summary>
    private Vector3? takenFrom;
    private bool setOut;
    private DateTime cutsceneAt;
    private TimeSpan nobody;
    private uint remembered;
    private int marks;
    private readonly BossLoot loot = new(CalmAfterBoss, cursor.Style.LootPatience);
    private Vector3? stoodAt;
    private DateTime stoodSince;
    private int? stuckAt;
    private bool wentBack;
    private bool rebuilt;
    private bool started;
    private bool touched;

    /// <summary>A fight began while it was in use.</summary>
    private bool wasHit;

    /// <summary>The fight goes on, but there has been nobody to hit for a long time.</summary>
    private bool isDeserted;
    private int usedAgain;

    /// <summary>The other ways that are used in this run, by step.</summary>
    private readonly Dictionary<int, Detour> detours = [];

    /// <summary>One that hasn't shown yet whether it helps.</summary>
    private int? trying;
    private int skipsInARow;
    private TimeSpan rested;

    /// <summary>The step that was begun. Whether it counts is only asked before.</summary>
    private int? begun;

    public int Index => cursor.Index;

    public (int Number, int Count) Progress => cursor.Progress;

    public PathStep? Step { get; private set; }

    public string? Problem { get; private set; }

    public int Deaths { get; private set; }

    /// <summary>With as many enemies or fewer it walks on in a fight, to pull more. Zero for never.</summary>
    public int PullsUntil { get; set; }

    /// <summary>Whether the path goes on through fights at the moment.</summary>
    public bool IgnoresFights => !this.stopsForCombat;

    /// <summary>How often there was no way on, whatever helped then.</summary>
    public int TimesStuck { get; private set; }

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

        this.WatchPlace(now, world);
        this.loot.Observe(cursor.Style.Loot && world.InCombat && world.InBossFight);
        this.Step = this.begun == cursor.Index && !cursor.IsDone ? cursor.Path.Steps[cursor.Index] : cursor.Arrive(world);
        if (pace is not null && !this.started)
        {
            if (pace.Start(cursor.Index) is not { } next)
            {
                this.Release(actions);
                return RunnerState.Running;
            }

            cursor.Jump(next.ToString(System.Globalization.CultureInfo.InvariantCulture));
            this.Step = cursor.Arrive(world);
            // A step that doesn't count for this character is done at once.
            if (cursor.Index != next)
                return RunnerState.Running;
            this.started = true;
        }

        if (this.Step is not { } step)
        {
            this.Release(actions);
            // Leaving everything out to the end isn't a way.
            if (this.trying is { } missed)
                return this.Fail(actions, $"There is no way to step {missed}.");
            if (pace?.HasMore() != true)
                return RunnerState.Done;
            this.started = false;
            return RunnerState.Running;
        }

        this.begun = cursor.Index;
        if (notes?.Find(cursor.Path, cursor.Index) is { Works: not Detour.None and var known } && CanUse(step, known))
            this.detours.TryAdd(cursor.Index, known);
        if (this.detours.GetValueOrDefault(cursor.Index) == Detour.Skip)
            return this.Next(actions);

        if (this.shortcut is { } used)
        {
            this.shortcut = used + passed;
            if (used < ShortcutLimit && !world.InCombat)
            {
                actions.AnswerYesNo(true);
                if (!world.IsReady)
                    return RunnerState.Running;
                var isThere = actions.Interact(Shortcuts);
                this.sawShortcut |= isThere;
                if (isThere || !this.sawShortcut && used < ShortcutShows)
                    return RunnerState.Running;
            }

            this.shortcut = null;
        }

        if (step.While?.Holds(world) == false)
            return this.Next(actions);

        var hasNobody = this.HasNobody(step, world, passed);
        if (world.InCombat && this.stopsForCombat && !hasNobody && !this.PullsMore(step, world) && !this.WorksInCombat(step))
        {
            this.Release(actions);
            this.walkFailures = 0;
            this.wasHit |= this.touched && step.Kind == StepKind.Interact;
            return RunnerState.Running;
        }

        // The boss may have come while the path was at another step. Its coffers count all the same.
        if (this.loot.IsDue && !world.InCombat && !this.forward && step.Kind is not (StepKind.Boss or StepKind.JumpTo) &&
            (step.At is not null || step.Kind is not (StepKind.StopForCombat or StepKind.Rotation or StepKind.Dodging)) &&
            !this.Loots(now, world, actions))
        {
            this.stoodAt = null;
            return RunnerState.Running;
        }

        if (this.Rests(step, world, passed))
        {
            actions.StopWalking();
            return RunnerState.Running;
        }

        if (!world.InCombat || hasNobody)
            this.spent += passed;
        if (this.spent > StepLimit)
            return this.Fail(actions, $"Step {cursor.Index} took too long.");

        if (!this.walked && step.At is not null && step.Kind is StepKind.Move or StepKind.Boss or StepKind.Treasure or StepKind.Interact or StepKind.KillInRange &&
            !this.sawBoss && mayWalk && !world.InCombat && world.IsReady &&
            cursor.Style is { Loot: true, OnlyBossLoot: false, LootWithin: > 0 and var reach } && actions.OpenCoffer(reach, true))
        {
            this.stoodAt = null;
            return RunnerState.Running;
        }

        if (!this.walked && step.Kind != StepKind.Boss)
        {
            if (this.Walk(now, step, world, actions, mayWalk) is { } state)
                return state;
        }

        this.acting += passed;
        if (!this.Act(step, world, actions, passed, mayWalk, now, out var stuck))
            return stuck ?? RunnerState.Running;

        if (step.Kind == StepKind.Tend && uint.TryParse(step.Arg(0), out var friend) &&
            world.HealthOf(friend, int.TryParse(step.Arg(1), out var friends) ? friends : 1) < 1)
        {
            cursor.Jump("-1");
            this.Reset(actions);
            return RunnerState.Running;
        }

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

    /// <summary>To be told when a loading screen begins.</summary>
    public void Loads(DateTime now)
    {
        if (this.setOut && !this.walked && this.diedAt is null && now - this.cutsceneAt > CutsceneCounts)
            this.takenFrom ??= this.lastPlace;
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

        this.StartAt(closest);
    }

    /// <summary>Goes on without finishing the current step.</summary>
    public void Skip(IPathActions actions) => this.Next(actions);

    public void StartAt(int step)
    {
        var steps = cursor.Path.Steps;
        // Settings before it still count.
        for (var i = 0; i < Math.Min(step, steps.Count); i++)
        {
            if (steps[i].Kind == StepKind.StopForCombat)
                this.stopsForCombat = steps[i].IsOn;
        }

        cursor.Jump(step.ToString(System.Globalization.CultureInfo.InvariantCulture));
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
                notes?.Died(cursor.Path, cursor.Index);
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
        {
            // The boss may be back at full health. When the fight is still going on, it is seen again right away.
            if (this.sawBoss)
            {
                this.sawBoss = this.walked = false;
                this.calm = TimeSpan.Zero;
                this.stoodAt = null;
                this.loot.Forget();
            }

            return false;
        }

        cursor.ReturnFromDeath();
        this.loot.Forget();
        this.Reset(actions);
        this.shortcut = TimeSpan.Zero;
        this.sawShortcut = false;
        return true;
    }

    private void WatchPlace(DateTime now, IPathWorld world)
    {
        if (!world.IsReady && (world.HasFlag("OccupiedInCutSceneEvent") || world.HasFlag("WatchingCutscene") || world.HasFlag("WatchingCutscene78")))
            this.cutsceneAt = now;
        if (this.setOut && world.HasFlag(ForcedJump))
            this.Loads(now);
        else if (this.takenFrom is null && world.IsReady)
            this.lastPlace = world.Position;
    }

    /// <summary>A barrier, a lift or a jump took the character on before it reached the place, which now lies behind.</summary>
    private bool WasTakenOn(Vector3 at, IPathWorld world)
    {
        if (this.takenFrom is not { } from || world.HasFlag(ForcedJump))
            return false;
        this.takenFrom = null;
        var left = Vector3.Distance(world.Position, at);
        return left >= Vector3.Distance(from, at) || this.NextPlace() is { } next && Vector3.Distance(world.Position, next) < left;
    }

    private Vector3? NextPlace() => cursor.Path.Steps.Skip(cursor.Index + 1).FirstOrDefault(x => x.At is not null)?.At;

    /// <summary>Some steps don't wait for the end of a fight once the character is at their place.</summary>
    private bool WorksInCombat(PathStep step) => step.Kind == StepKind.Boss || (this.walked || step.At is null) &&
        step.Kind is StepKind.WaitFor or StepKind.StopForCombat or StepKind.Rotation or StepKind.Dodging or StepKind.Command or StepKind.Attack or
            StepKind.Target or StepKind.Outlast or StepKind.Shoot;

    /// <summary>The fight goes on without anyone who can be hit, for example because they stayed behind.</summary>
    private bool HasNobody(PathStep step, IPathWorld world, TimeSpan passed)
    {
        this.nobody = !world.InCombat ? TimeSpan.Zero : world.Attackers == 0 && !world.InBossFight ? this.nobody + passed : TimeSpan.Zero;
        return this.isDeserted = this.nobody >= (step.Kind == StepKind.Boss ? BossGoneLimit : NobodyLimit);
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

        if (step.Kind == StepKind.Move && this.WasTakenOn(at, world))
        {
            actions.StopWalking();
            this.walked = true;
            this.walkFailures = 0;
            this.GotOn();
            return null;
        }

        if (now < this.walkAgain)
            return RunnerState.Running;

        this.setOut = true;
        var detour = this.detours.GetValueOrDefault(cursor.Index);
        var isStraight = step.IsStraight && detour == Detour.None && this.walkFailures < StraightTries;
        var state = isStraight ? actions.WalkStraight(at) : actions.WalkTo(at, detour == Detour.Near ? Near : this.Within(step, at));
        // Nothing more comes after the end of the line, even when it is a little above or below.
        if (isStraight && state == WalkState.Failed && Vector2.Distance(new Vector2(world.Position.X, world.Position.Z), new Vector2(at.X, at.Z)) <= Beside)
            state = WalkState.Arrived;
        if (state == WalkState.Walking && this.StandsStill(now, world.Position, actions.IsSearching))
        {
            actions.StopWalking();
            state = WalkState.Failed;
        }

        switch (state)
        {
            case WalkState.Arrived:
                this.walked = true;
                this.walkFailures = 0;
                this.GotOn();
                return null;
            case WalkState.Failed:
                this.walkAgain = now + WalkPause;
                return ++this.walkFailures >= WalkTries ? this.Rescue(world, actions) : RunnerState.Running;
            default:
                return RunnerState.Running;
        }
    }

    private float Within(PathStep step, Vector3 at) => step.Kind switch
    {
        StepKind.Interact or StepKind.Treasure => 2,
        StepKind.Move when this.NextPlace() is { } next && Vector3.Distance(at, next) > FarApart => Exactly,
        _ => Close,
    };

    private bool StandsStill(DateTime now, Vector3 position, bool isSearching)
    {
        // The navigation has its own limits for that, and tells why there is no way.
        if (isSearching)
        {
            this.stoodAt = null;
            return false;
        }

        if (this.stoodAt is { } before && Vector3.Distance(before, position) < Stand)
            return cursor.Style.StandsStill > TimeSpan.Zero && now - this.stoodSince >= cursor.Style.StandsStill && this.Forget();
        (this.stoodAt, this.stoodSince) = (position, now);
        return false;
    }

    private bool Forget()
    {
        this.stoodAt = null;
        return true;
    }

    /// <summary>Tries another way to a step that can't be reached, before it gives up.</summary>
    private RunnerState Rescue(IPathWorld world, IPathActions actions)
    {
        this.stuckAt = Math.Max(this.stuckAt ?? 0, cursor.Index);
        this.walkFailures = 0;
        this.TimesStuck++;
        notes?.Stuck(cursor.Path, cursor.Index);
        if (!this.wentBack)
        {
            this.wentBack = true;
            var back = 0;
            // Nothing is done twice on the way back: a used door doesn't open again.
            while (back < cursor.Style.ReturnSteps && cursor.Index - back - 1 >= 0 && cursor.Path.Steps[cursor.Index - back - 1].Kind is StepKind.Move or StepKind.Note)
                back++;
            // But one that can still be used may never have opened.
            if (cursor.Style.ReturnSteps > 0 && cursor.Index - back - 1 is >= 0 and var before && cursor.Path.Steps[before] is { Kind: StepKind.Interact } door &&
                this.IdsOf(door).Any(x => world.Find(x) is { IsTargetable: true }))
                back++;
            if (back > 0)
            {
                cursor.Jump($"-{back}");
                this.Reset(actions);
                return RunnerState.Running;
            }
        }

        if (!this.rebuilt)
        {
            this.rebuilt = true;
            actions.RebuildMap();
            return RunnerState.Running;
        }

        if (pace is null && this.NextDetour(cursor.Path.Steps[cursor.Index]) is { } detour)
        {
            this.detours[cursor.Index] = detour;
            this.trying = cursor.Index;
            this.skipsInARow = detour == Detour.Skip ? this.skipsInARow + 1 : this.skipsInARow;
            return detour == Detour.Skip ? this.Next(actions) : RunnerState.Running;
        }

        return this.Fail(actions, $"There is no way to step {cursor.Index}.");
    }

    private Detour? NextDetour(PathStep step) => this.detours.GetValueOrDefault(cursor.Index) switch
    {
        Detour.None when CanUse(step, Detour.Near) => Detour.Near,
        Detour.None or Detour.Near when CanUse(step, Detour.Skip) && this.skipsInARow < SkipsInARow => Detour.Skip,
        _ => null,
    };

    /// <summary>A place on the way can be missed, and so can a coffer. Anything else is needed to get on.</summary>
    private static bool CanUse(PathStep step, Detour detour) =>
        step.Kind == StepKind.Move || step.Kind == StepKind.Treasure && detour == Detour.Skip;

    /// <summary>The character arrived somewhere, so what was tried before has helped.</summary>
    private void GotOn()
    {
        this.skipsInARow = 0;
        if (this.trying is not { } step || step == cursor.Index && this.detours[step] == Detour.Skip)
            return;
        this.trying = null;
        // Going back to an earlier step says nothing.
        if (cursor.Index < step)
            return;
        for (var i = step; i >= 0 && this.detours.TryGetValue(i, out var helped); i--)
            notes?.Worked(cursor.Path, i, helped);
    }

    /// <summary>Goes on in a fight only for a place on the way, and never into the next boss.</summary>
    private bool PullsMore(PathStep step, IPathWorld world) => this.PullsUntil > 0 && step.Kind == StepKind.Move && world.Health >= HealthToPull && !world.InBossFight &&
        world.Attackers <= this.PullsUntil && !cursor.Path.Steps.Skip(cursor.Index + 1).Take(StepsBeforeBoss).Any(x => x.Kind == StepKind.Boss);

    private bool Rests(PathStep step, IPathWorld world, TimeSpan passed)
    {
        if (world.InCombat || this.walked || step.Kind is not (StepKind.Move or StepKind.Boss) || notes?.IsDangerousAt(cursor.Path, cursor.Index) != true ||
            world.Health >= Rested || this.rested >= RestLimit)
            return false;
        this.rested += passed;
        return true;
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
                return step.Until?.Holds(world) != false || step.Until is CombatCondition && this.acting >= FightLimit;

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
                // No coffer opens in a fight, and a path may lead here without stopping for one.
                if (world.InCombat)
                {
                    if (this.isDeserted)
                        return true;
                    actions.StopWalking();
                    this.acting = TimeSpan.Zero;
                    return false;
                }

                return !world.IsReady ? this.acting >= CofferLimit : !actions.OpenCoffer(CofferReach) || this.acting >= CofferLimit;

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
                return (!world.InCombat || this.isDeserted) && !actions.Engage(range);

            case StepKind.Boss:
                return this.Boss(step, world, actions, passed, mayWalk, now, out stuck);

            case StepKind.AnswerReward:
                return actions.AnswerReward(step.IsOn) || this.acting >= InteractLimit;

            case StepKind.JumpTo:
                if (PathStep.ParsePoint(step.Arg(0)) is not { } landing)
                    return true;
                var way = actions.WalkStraight(landing);
                if (!this.acted && this.acting >= TimeSpan.FromMilliseconds(int.TryParse(step.Arg(1), out var delay) && delay > 0 ? delay : 100))
                {
                    this.acted = true;
                    actions.Jump();
                }

                if ((!this.acted || way == WalkState.Walking) && this.acting < JumpLimit)
                    return false;
                actions.StopWalking();
                return true;

            case StepKind.UseAction:
                if (step.Arg(0) is not { } type || !uint.TryParse(step.Arg(1), out var action) || world.ActionStatus(type, action) == NotLearned)
                    return true;
                if (world.ActionStatus(type, action) != 0 || !world.IsReady)
                    return this.acting >= InteractLimit;
                actions.UseAction(type, action);
                return true;

            case StepKind.Face:
                if (PathStep.ParsePoint(step.Arg(0)) is { } view)
                    actions.Face(view);
                return true;

            case StepKind.Vote:
                // A vote that was just made closes the window for the next ones.
                return actions.Vote(step.Number(0)) || this.acting >= TimeSpan.FromSeconds(2);

            case StepKind.BlueSpell:
                if (world.InCombat || !world.IsReady)
                    return false;
                if (int.TryParse(step.Arg(1), out var spell))
                    actions.SetBlueSpell(spell, step.IsOn);
                return true;

            case StepKind.BossModule:
                if (step.Arg(1) is { } module)
                    actions.SetBossModule(module, step.IsOn);
                return true;

            case StepKind.Mark:
                if (this.marks < step.Args.Count && this.acting >= MarkPause * this.marks)
                    actions.MarkNext(step.Args[this.marks++]);
                return this.marks >= step.Args.Count && this.acting >= MarkPause * this.marks;

            case StepKind.Remember:
                foreach (var pair in step.Args.Select(x => x.Split(':')))
                {
                    if (pair.Length != 2 || !uint.TryParse(pair[0], out var seen) || !uint.TryParse(pair[1], out var later) || world.Find(seen) is not { IsTargetable: true })
                        continue;
                    this.remembered = later;
                    return true;
                }

                return this.acting >= InteractLimit;

            case StepKind.Shoot:
                actions.Shoot(step.IsOn);
                return !step.IsOn || step.Args.Count < 2 || this.Interact(step, world, actions);

            case StepKind.Tend:
                actions.SetRotation(world.Health < Hurt);
                return this.acting >= TimeSpan.FromSeconds(0.5);

            case StepKind.Outlast:
                if (uint.TryParse(step.Arg(0), out var guest) && world.Find(guest) is { } found)
                {
                    actions.SetRotation(world.Health < Hurt);
                    if (!world.InCombat && world.IsReady)
                        actions.WalkTo(found.Position, 3);
                    return false;
                }

                actions.SetRotation(true);
                return true;

            case StepKind.Unsupported:
                stuck = this.Fail(actions, $"Step {cursor.Index} needs \"{step.Arg(0)}\", which Tireless Duty can't do.");
                return false;

            default:
                return true;
        }
    }

    private uint[] IdsOf(PathStep step) => [.. step.Args.Select(x => x == Remembered ? this.remembered : uint.TryParse(x, out var id) ? id : 0).Where(x => x > 0)];

    private bool Interact(PathStep step, IPathWorld world, IPathActions actions)
    {
        var ids = this.IdsOf(step);
        if (!world.IsReady)
        {
            // A cast, a talk, a cutscene or a loading screen: it worked. Only a question still has to be answered.
            this.busy |= this.touched;
            actions.AdvanceTalk();
            if (int.TryParse(step.Answer, out var option))
                actions.PickOption(option);
            else
                actions.AnswerYesNo(step.Answer != "no");
            return false;
        }

        // A hit ends the cast, and then the door is still closed.
        if (this.wasHit && this.usedAgain < MostUses && ids.Any(x => world.Find(x) is { IsTargetable: true }))
        {
            this.usedAgain++;
            this.wasHit = this.busy = this.touched = false;
        }

        if (this.busy)
            return true;
        var isThere = actions.Interact(ids);
        this.touched |= isThere;
        return !isThere && this.acting >= TimeSpan.FromSeconds(3) || this.acting >= InteractLimit;
    }

    private bool Boss(PathStep step, IPathWorld world, IPathActions actions, TimeSpan passed, bool mayWalk, DateTime now, out RunnerState? stuck)
    {
        stuck = null;
        if (world.InCombat && !this.isDeserted)
        {
            this.sawBoss |= world.InBossFight;
            this.calm = TimeSpan.Zero;
            this.Release(actions);
            return false;
        }

        if (this.sawBoss)
        {
            if (cursor.Style.Loot)
                return this.Loots(now, world, actions);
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

        // Someone else defeated it, or nobody could tell that it was a boss.
        if (cursor.Style.Loot && actions.OpenCoffer(BossLootReach))
            return false;

        // The boss may take a moment to show up, or is already gone.
        this.calm += passed;
        return this.calm >= NoBoss;
    }

    /// <summary>Returns true when the coffers of the last boss are open.</summary>
    private bool Loots(DateTime now, IPathWorld world, IPathActions actions)
    {
        var opens = false;
        var isDone = this.loot.Update(now, world.IsReady, () => opens = actions.OpenCoffer(BossLootReach));
        if (!opens)
            actions.StopWalking();
        return isDone;
    }

    private RunnerState Next(IPathActions actions)
    {
        if (cursor.Index >= this.stuckAt)
        {
            this.stuckAt = null;
            this.wentBack = this.rebuilt = false;
        }

        cursor.Advance();
        this.Reset(actions);
        return RunnerState.Running;
    }

    private void Reset(IPathActions actions)
    {
        if (this.forward)
            this.Release(actions);
        this.spent = this.acting = this.calm = this.rested = TimeSpan.Zero;
        this.stoodAt = this.takenFrom = null;
        this.setOut = false;
        this.walked = this.sawBoss = this.busy = this.touched = this.wasHit = this.acted = this.started = false;
        this.usedAgain = 0;
        this.begun = null;
        this.walkFailures = this.marks = 0;
        this.walkAgain = default;
    }

    private RunnerState Fail(IPathActions actions, string problem)
    {
        this.Release(actions);
        this.Problem = problem;
        return RunnerState.Stuck;
    }
}
