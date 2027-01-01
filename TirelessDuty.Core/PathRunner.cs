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

    /// <summary>Whether the map still learns its jumps, so that a way may be found in a moment. Ends by itself when nothing comes of it.</summary>
    bool IsMapGrowing { get; }

    void StopWalking();

    /// <summary>Walks up to the closest of these objects and uses it. Returns false when none can be used.</summary>
    bool Interact(IReadOnlyList<uint> baseIds);

    /// <summary>The object that the last call of <see cref="Interact"/> used. Null when it just walked up to one.</summary>
    uint? LastUsed { get; }

    /// <summary>Opens a closed coffer close by. Returns false when there is none.</summary>
    /// <param name="beside">Whether it only counts when the way to it is short, because the path doesn't lead there.</param>
    bool OpenCoffer(float radius, bool beside = false);

    /// <summary>Lets the navigation look at the surroundings again, because its map must be wrong.</summary>
    void RebuildMap();

    /// <summary>Walks up to the closest enemy and attacks it. Returns false when there is none.</summary>
    /// <param name="around">Only enemies around this place and on its floor count. Without it those around the character do.</param>
    bool Engage(float radius, Vector3? around = null);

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

    /// <summary>How long a path may go back again and again at the same step, without the fights.</summary>
    private static readonly TimeSpan LoopLimit = TimeSpan.FromMinutes(5);

    /// <summary>How long it looks for a way to the enemies of a place without any fight.</summary>
    private static readonly TimeSpan KillLimit = TimeSpan.FromMinutes(2);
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
    private static readonly TimeSpan MapPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CalmAfterBoss = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NoBoss = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CofferLimit = TimeSpan.FromSeconds(30);
    /// <summary>How often something is used again after a hit. Some things can always be used, and then it worked.</summary>
    private const int MostUses = 2;

    private static readonly TimeSpan InteractLimit = TimeSpan.FromSeconds(20);

    /// <summary>An object may take a moment to show up after a fight.</summary>
    private static readonly TimeSpan ObjectShows = TimeSpan.FromSeconds(10);

    /// <summary>The same for one that was used before in this run.</summary>
    private static readonly TimeSpan ObjectShowsAgain = TimeSpan.FromSeconds(3);

    /// <summary>The game takes a moment to say that something was used.</summary>
    private static readonly TimeSpan ObjectSettles = TimeSpan.FromSeconds(0.7);

    /// <summary>Ids from here on are doors, levers and the like, and not people.</summary>
    private const uint FirstThing = 2000000;
    private const float BesideThing = 10;
    private static readonly TimeSpan MarkPause = TimeSpan.FromSeconds(0.6);
    private static readonly TimeSpan JumpLimit = TimeSpan.FromSeconds(6);

    /// <summary>It keeps running this long after a jump, and then lands.</summary>
    private static readonly TimeSpan JumpRuns = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan JumpLands = TimeSpan.FromSeconds(0.5);
    private const float CofferReach = 10;
    private const float BossLootReach = 40;

    /// <summary>The same when the path knows that the coffer is farther away.</summary>
    private const float MostBossLootReach = 70;

    /// <summary>A strong enemy farther from the place of the boss than this is another one on the way.</summary>
    private const float BossPlace = 60;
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

    /// <summary>The one that was used at this step. Others with the same purpose may be usable all the time.</summary>
    private uint? thing;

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

    /// <summary>The first one that was left out since the character last arrived somewhere. That is where it went wrong.</summary>
    private int? missed;

    /// <summary>The steps that were done from where the character stood, until it arrives somewhere again.</summary>
    private readonly List<int> onTheSpot = [];

    /// <summary>For each step that goes back, how long it has been doing so.</summary>
    private readonly Dictionary<int, TimeSpan> loops = [];

    /// <summary>The steps whose object was used in this run.</summary>
    private readonly HashSet<int> used = [];
    private TimeSpan? freeAt;
    private bool searchesGrowingMap;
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

    /// <summary>Whether it found no way, but the map isn't finished yet.</summary>
    public bool WaitsForMap { get; private set; }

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
                return this.Fail(actions, $"There is no way to step {this.missed ?? missed}.");
            if (pace?.HasMore() != true)
                return RunnerState.Done;
            this.started = false;
            return RunnerState.Running;
        }

        this.begun = cursor.Index;
        foreach (var at in this.loops.Keys.ToList())
        {
            if (at < cursor.Index)
                this.loops.Remove(at);
            else if (!world.InCombat)
                this.loops[at] += passed;
        }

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
            if (step.Kind == StepKind.KillInRange)
                this.acting = TimeSpan.Zero;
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

        // A long cutscene isn't the fault of the step.
        if ((!world.InCombat || hasNobody) && !((this.WaitsForMap || this.searchesGrowingMap) && actions.IsMapGrowing) && this.cutsceneAt != now)
            this.spent += passed;
        if (this.spent > StepLimit)
            return this.TimeUp(step, actions);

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

        if (step.Kind is StepKind.Interact or StepKind.Boss && this.detours.GetValueOrDefault(cursor.Index) == Detour.Here)
        {
            if (this.touched || this.sawBoss)
                this.GotOn();
            else if (pace is null)
                return this.LeaveOut(actions) ? RunnerState.Running : this.NoWay(actions);
        }

        if (step.Kind == StepKind.Tend && uint.TryParse(step.Arg(0), out var friend) &&
            world.HealthOf(friend, int.TryParse(step.Arg(1), out var friends) ? friends : 1) < 1 && this.MayGoBack())
        {
            cursor.Jump("-1");
            this.Reset(actions);
            return RunnerState.Running;
        }

        if (step.Kind == StepKind.GoToStep)
        {
            // What it asks for may only be seen from its place.
            if (step.At is not null && step.When?.Holds(world) == false)
                return this.Next(actions);
            var from = cursor.Index;
            if (!cursor.Jump(step.Arg(0)))
                return this.Fail(actions, $"Step {cursor.Index} leads nowhere.");
            if (cursor.Index <= from)
            {
                var back = cursor.Index;
                cursor.Jump(from.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (!this.MayGoBack())
                    return this.Next(actions);
                cursor.Jump(back.ToString(System.Globalization.CultureInfo.InvariantCulture));
                // An object that couldn't be reached gets another chance.
                for (var i = back; i <= from; i++)
                {
                    if (cursor.Path.Steps[i].Kind is StepKind.Interact or StepKind.Boss)
                        this.detours.Remove(i);
                }
            }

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
            if (steps[i].Kind is StepKind.StopForCombat or StepKind.Boss)
                this.stopsForCombat = steps[i].Kind == StepKind.Boss || steps[i].IsOn;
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
                // Running through the same enemies again would end the same way.
                this.stopsForCombat = true;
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
        this.loops.Clear();
        this.loot.Forget();
        this.ForgetDetours();
        this.Reset(actions);
        this.shortcut = TimeSpan.Zero;
        this.sawShortcut = false;
        return true;
    }

    /// <summary>From the entrance everything has to be reached again.</summary>
    private void ForgetDetours()
    {
        foreach (var (at, way) in this.detours.ToList())
        {
            if (way == Detour.Here || cursor.Path.Steps[at].Kind is StepKind.Interact or StepKind.Boss)
                this.detours.Remove(at);
        }

        this.onTheSpot.Clear();
        this.trying = this.missed = this.stuckAt = null;
        this.skipsInARow = 0;
        this.wentBack = this.rebuilt = false;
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
        if (step.At is not { } at || this.detours.GetValueOrDefault(cursor.Index) == Detour.Here)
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

        // As soon as the map is finished it tries again.
        var growing = this.WaitsForMap && actions.IsMapGrowing;
        if (now < this.walkAgain && (growing || !this.WaitsForMap))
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

        if (state == WalkState.Failed && !isStraight && actions.IsMapGrowing)
        {
            this.WaitsForMap = true;
            this.walkAgain = now + MapPause;
            return RunnerState.Running;
        }

        this.WaitsForMap = false;
        // The navigation may wait for the same by itself.
        this.searchesGrowingMap = state == WalkState.Walking && !isStraight && actions.IsSearching && actions.IsMapGrowing;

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
        // It runs on from here to the edge.
        StepKind.Jump => Exactly,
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
        var step = cursor.Path.Steps[cursor.Index];
        this.walkFailures = 0;
        this.TimesStuck++;
        notes?.Stuck(cursor.Path, cursor.Index);
        if (IsSetting(step) || CanStay(step) && notes?.Find(cursor.Path, cursor.Index)?.Works == Detour.Here)
            return this.Stay(actions);

        this.stuckAt = Math.Max(this.stuckAt ?? 0, cursor.Index);
        if (!this.wentBack)
        {
            this.wentBack = true;
            var back = 0;
            // Nothing is done twice on the way back: a used door doesn't open again.
            while (back < cursor.Style.ReturnSteps && cursor.Index - back - 1 >= 0 && cursor.Path.Steps[cursor.Index - back - 1] is var last &&
                   (last.Kind is StepKind.Move or StepKind.Note or StepKind.KillInRange || IsSetting(last)))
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

        var tried = this.detours.GetValueOrDefault(cursor.Index);
        // A team goes the same way, step by step.
        if (pace is null && tried == Detour.None && step.Kind != StepKind.Treasure)
        {
            this.detours[cursor.Index] = Detour.Near;
            if (CanUse(step, Detour.Near))
                this.trying = cursor.Index;
            return RunnerState.Running;
        }

        if (step.Kind is not (StepKind.Move or StepKind.Treasure))
            return this.Stay(actions);
        return pace is null && this.LeaveOut(actions) ? RunnerState.Running : this.NoWay(actions);
    }

    /// <summary>Does the step from where the character stands.</summary>
    private RunnerState Stay(IPathActions actions)
    {
        actions.StopWalking();
        this.detours[cursor.Index] = Detour.Here;
        if (CanStay(cursor.Path.Steps[cursor.Index]))
            this.onTheSpot.Add(cursor.Index);
        return RunnerState.Running;
    }

    /// <summary>Goes on to the next step, in case that one can be reached. Returns false when that was done too often.</summary>
    private bool LeaveOut(IPathActions actions)
    {
        if (this.skipsInARow >= SkipsInARow)
            return false;
        this.detours[cursor.Index] = Detour.Skip;
        this.trying = cursor.Index;
        this.missed ??= cursor.Index;
        this.skipsInARow++;
        this.Next(actions);
        return true;
    }

    private RunnerState NoWay(IPathActions actions) => this.Fail(actions, $"There is no way to step {this.missed ?? cursor.Index}.");

    /// <summary>The step goes on for much too long. Most of them aren't worth the whole run.</summary>
    private RunnerState TimeUp(PathStep step, IPathActions actions)
    {
        actions.StopWalking();
        if (step.Kind is not (StepKind.Move or StepKind.Interact or StepKind.Boss))
            return this.Next(actions);
        // It may have taken that long to find out that there is no way, and then it can still work from here.
        if (step.Kind != StepKind.Move && !this.walked && this.detours.GetValueOrDefault(cursor.Index) != Detour.Here)
        {
            this.spent = this.acting = TimeSpan.Zero;
            return this.Stay(actions);
        }

        var problem = $"Step {cursor.Index} took too long.";
        return pace is null && cursor.Index + 1 < cursor.Path.Steps.Count && this.LeaveOut(actions) ? RunnerState.Running : this.Fail(actions, problem);
    }

    /// <summary>Whether the path may go back from this step once more.</summary>
    private bool MayGoBack()
    {
        this.loops.TryAdd(cursor.Index, TimeSpan.Zero);
        return this.loops[cursor.Index] < LoopLimit;
    }

    /// <summary>Only a place on the way can be left out for good, and so can a coffer.</summary>
    private static bool CanUse(PathStep step, Detour detour) =>
        detour is Detour.Near or Detour.Skip && (step.Kind == StepKind.Move || step.Kind == StepKind.Treasure && detour == Detour.Skip);

    /// <summary>Whether it is worth remembering that the step also works from somewhere else. A boss or a door is always worth a try.</summary>
    private static bool CanStay(PathStep step) => step.Kind is not (StepKind.Move or StepKind.Treasure or StepKind.Interact or StepKind.Boss);

    /// <summary>It does the same wherever the character stands.</summary>
    private static bool IsSetting(PathStep step) =>
        step.Kind is StepKind.StopForCombat or StepKind.Rotation or StepKind.Dodging or StepKind.BossModule or StepKind.Checkpoint;

    /// <summary>The character arrived somewhere, so what was tried before has helped.</summary>
    private void GotOn()
    {
        this.skipsInARow = 0;
        this.missed = null;
        foreach (var done in this.onTheSpot.Where(x => x < cursor.Index))
            notes?.Worked(cursor.Path, done, Detour.Here);
        this.onTheSpot.Clear();
        if (this.trying is not { } step || step == cursor.Index && this.detours.GetValueOrDefault(step) == Detour.Skip)
            return;
        this.trying = null;
        // Going back to an earlier step says nothing.
        if (cursor.Index < step)
            return;
        for (var i = step; i >= 0 && this.detours.TryGetValue(i, out var helped); i--)
        {
            if (CanUse(cursor.Path.Steps[i], helped))
                notes?.Worked(cursor.Path, i, helped);
        }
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
                // It runs to the edge first.
                var run = TimeSpan.FromMilliseconds(Math.Max(step.Number(0), 0));
                if (!this.acted && !this.forward && run > TimeSpan.Zero && world.IsReady)
                {
                    this.forward = true;
                    actions.WalkForward(true);
                }

                if (!this.acted && this.acting >= run)
                {
                    this.acted = true;
                    this.acting = run;
                    actions.Jump();
                }

                if (this.acted && this.forward && this.acting >= run + JumpRuns)
                    this.Release(actions);
                return this.acted && this.acting >= run + JumpLands;

            case StepKind.WalkForward:
                // A loading screen or a jump of the game takes it on from there, and running on behind that leads anywhere.
                var isTaken = !world.IsReady || world.HasFlag(ForcedJump);
                if (this.forward && isTaken)
                {
                    this.Release(actions);
                    this.acted = true;
                }

                if (this.acted)
                    return !isTaken;

                if (this.acting >= TimeSpan.FromMilliseconds(step.Number(0)))
                {
                    this.Release(actions);
                    return true;
                }

                if (!this.forward && !isTaken)
                {
                    this.forward = true;
                    actions.WalkForward(true);
                }

                return false;

            case StepKind.Attack:
                return world.InCombat || !actions.Engage(25) || this.acting >= TimeSpan.FromMilliseconds(step.Number(10000));

            case StepKind.KillInRange:
                var range = float.TryParse(step.Arg(0), System.Globalization.CultureInfo.InvariantCulture, out var radius) ? radius : 15;
                if (world.InCombat && !this.isDeserted)
                {
                    this.acting = TimeSpan.Zero;
                    return false;
                }

                // Some can't be reached from here, and the path goes on all the same.
                return !actions.Engage(range, step.At) || this.acting >= KillLimit;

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
        if (this.wasHit && this.usedAgain < MostUses && this.thing is { } used && world.Find(used) is { IsTargetable: true })
        {
            this.usedAgain++;
            this.wasHit = this.busy = this.touched = false;
        }

        if (this.busy)
        {
            // When the cast was broken off it can still be used.
            if (this.usedAgain == 0 && this.acting < InteractLimit && this.thing is >= FirstThing and var before &&
                world.Find(before) is { IsTargetable: true } still && Vector3.Distance(still.Position, world.Position) <= BesideThing)
            {
                this.freeAt ??= this.acting;
                if (this.acting - this.freeAt < ObjectSettles)
                    return false;
                this.usedAgain++;
                this.busy = false;
                return false;
            }

            this.used.Add(cursor.Index);
            return true;
        }

        var isThere = actions.Interact(ids);
        if (isThere && actions.LastUsed is { } last)
            (this.touched, this.thing) = (true, last);
        if (!isThere && (this.usedAgain > 0 || this.acting >= (this.touched || this.used.Contains(cursor.Index) ? ObjectShowsAgain : ObjectShows)))
            return true;
        return this.acting >= InteractLimit;
    }

    private bool Boss(PathStep step, IPathWorld world, IPathActions actions, TimeSpan passed, bool mayWalk, DateTime now, out RunnerState? stuck)
    {
        stuck = null;
        if (this.walked || this.sawBoss)
            this.stopsForCombat = true;
        if (world.InCombat && !this.isDeserted)
        {
            // Some of the others on the way are as strong as a boss.
            this.sawBoss |= world.InBossFight && (this.walked || step.At is not { } place || Vector3.Distance(place, world.Position) <= BossPlace);
            this.calm = TimeSpan.Zero;
            this.Release(actions);
            return false;
        }

        // The fight is over, but nobody won it.
        if (this.sawBoss && world.IsBossBack)
        {
            this.sawBoss = this.walked = false;
            this.calm = TimeSpan.Zero;
            this.loot.Forget();
        }

        if (this.sawBoss)
        {
            if (cursor.Style.Loot)
                return this.Loots(now, world, actions, LootReach(step, world));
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
        if (cursor.Style.Loot && actions.OpenCoffer(LootReach(step, world)))
            return false;

        // The boss may take a moment to show up, or is already gone.
        this.calm += passed;
        return this.calm >= NoBoss;
    }

    /// <summary>A path can tell where the coffer of a boss stands.</summary>
    private static float LootReach(PathStep step, IPathWorld world) => PathStep.ParsePoint(step.Arg(0)) is { } coffer
        ? Math.Clamp(Vector3.Distance(coffer, world.Position) + 5, BossLootReach, MostBossLootReach) : BossLootReach;

    /// <summary>Returns true when the coffers of the last boss are open.</summary>
    private bool Loots(DateTime now, IPathWorld world, IPathActions actions, float reach = BossLootReach)
    {
        var opens = false;
        var isDone = this.loot.Update(now, world.IsReady, () => opens = actions.OpenCoffer(reach));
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
        this.walked = this.sawBoss = this.busy = this.touched = this.wasHit = this.acted = this.started = this.WaitsForMap = this.searchesGrowingMap = false;
        this.freeAt = null;
        this.thing = null;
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
