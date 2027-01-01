using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.DutyState;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using TirelessDuty.Chores;
using TirelessDuty.Core;
using TirelessDuty.Crucible;
using TirelessDuty.DeepDungeons;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Driving;

internal enum Stage
{
    Idle,
    Preparing,

    /// <summary>Something short that the next duty needs first, such as another gearset.</summary>
    Errand,
    Queueing,
    InDuty,
    Finishing,
    Leaving,

    /// <summary>Repairs, retainers and the like.</summary>
    Chores,
}

/// <summary>How a session was asked for.</summary>
internal sealed record SessionOptions
{
    /// <summary>Without any chores, for other plugins that do that themselves.</summary>
    public bool Bare { get; init; }

    public bool Loot { get; init; } = true;

    public bool Leave { get; init; } = true;

    /// <summary>Stops at the door, so that the player can play.</summary>
    public bool OnlyQueue { get; init; }

    /// <summary>For a character who comes along with the leader of a team, and waits for the next duty afterwards.</summary>
    public bool IsMember { get; init; }

    /// <summary>Nobody may be at the keyboard.</summary>
    public bool IsAlone { get; init; }
}

/// <summary>Works through a plan: queues, plays, leaves, tidies up and goes on. Framework thread only.</summary>
internal sealed class Session : IDisposable
{
    /// <summary>The reason when the player stops it, who doesn't have to be told about that.</summary>
    public const string ByPlayer = "Stopped.";

    /// <summary>After this many failures leveling leaves a duty out until the next start.</summary>
    private const int TriesPerDuty = 2;

    /// <summary>How many duties it may leave out that way before something else must be wrong.</summary>
    private const int MostForgiven = 3;

    private const float TimeIsUp = 5;

    private readonly FightWatch fight = new();
    private readonly Dictionary<uint, int> failedDuties = [];
    private int forgiven;
    private bool isChasing;
    private bool isTimeUp;

    /// <summary>The offers to be raised.</summary>
    private static readonly uint[] RaiseStatuses = [148, 1140];

    /// <summary>Farther apart than a party can be behind a closed ring.</summary>
    private const float Entrance = 45;

    /// <summary>Nothing hits from here.</summary>
    private const float OutOfReach = 25;

    private const float SeesCoffers = 50;
    private static readonly TimeSpan LastCofferPatience = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LastCofferLimit = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);
    // A fight or a cutscene can keep the character inside for a while, and giving up here would end the whole list.
    private static readonly TimeSpan LeaveLimit = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan WorthWaiting = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DangerLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RecoveryLimit = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan LessonEnds = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan WearBackLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RollLimit = TimeSpan.FromSeconds(60);
    /// <summary>For a map that doesn't get any further.</summary>
    private static readonly TimeSpan MapLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LootArrives = TimeSpan.FromSeconds(4);

    /// <summary>The leader may take longer to load the duty.</summary>
    private static readonly TimeSpan LeaderLimit = TimeSpan.FromSeconds(60);

    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly PathLibrary paths;
    private readonly Navigation navigation;
    private readonly BossMod bossMod;
    private readonly Rotation rotation;
    private readonly RunHistory history;
    private readonly Messenger messenger;
    private readonly Learned learned;
    private readonly LazyLoot lazyLoot = new();
    private readonly DutyFinder finder = new();
    private readonly World world;
    private readonly Character character;
    private readonly Errands errands;
    private readonly Entrances entrances;

    private SessionOptions options = new();
    private RunPlan? plan;
    private PlanEntry? entry;
    private QueueMachine? queue;
    private bool submitted;
    private DateTime queuedAt;
    private DateTime enteredAt;
    private int waited;

    /// <summary>The job and what it had earned when the duty began.</summary>
    private (uint Job, long Experience) before;

    /// <summary>For leveling with all jobs: the gearsets that didn't work.</summary>
    private readonly HashSet<int> unfit = [];

    /// <summary>What the player wore before a job was chosen for them, or zero. Entries without a choice go back to it.</summary>
    private int ownGearset;

    /// <summary>The list for the Crucible that was in use at the start.</summary>
    private string? ownFavorites;
    private DateTime lastCoffer;
    private BossLoot? leftovers;
    private bool turnsCamera;

    /// <summary>Whether the player got a message about the end already.</summary>
    private bool wasTold;
    private int? firstStep;

    /// <summary>The path to use in this duty instead of the best one.</summary>
    private DutyPath? givenPath;

    /// <summary>Who started it. Nothing goes on with somebody else.</summary>
    private ulong startedAs;

    /// <summary>For a member of a team, whose list always has a single duty.</summary>
    private int runsWithTeam;
    private DateTime pausedAt;

    /// <summary>All pauses so far, so that nothing runs out of time because of them.</summary>
    private TimeSpan paused;

    /// <summary>The way into a duty that isn't in the Duty Finder.</summary>
    private Routine? entering;

    /// <summary>The errand or the chore of the moment.</summary>
    private Routine? work;
    private Chore? chore;
    private Queue<Chore> chores = [];
    private Action? afterwards;
    private IDriver? driver;
    private EntryMode mode;
    private bool completed;
    private bool wasDead;
    private int deaths;
    private DateTime deadSince;
    private DateTime? closedSince;
    private DateTime stageSince;
    private DateTime nextLeave;
    private string? lastProblem;

    /// <summary>Set once the list is over and only the own gearset is still to be put on.</summary>
    private string? endReason;
    private PathRecorder? learning;

    /// <summary>The path in use and what is known about it, or null when it isn't one of the library.</summary>
    private (string Id, PathNotes Notes, PathRunner Runner)? noted;

    /// <summary>Whom the character fought last.</summary>
    private (uint Id, string Name) opponent;
    private int deathsKnown;
    private bool isExplained = true;

    /// <summary>What a defeat asks for before it goes on, or none of it.</summary>
    private Care recovery;
    private DateTime recoverySince;

    /// <summary>The path of this run ended in nowhere, even if the player finished the duty then.</summary>
    private bool pathFailed;
    private string? lastNews;

    /// <summary>What was last heard of the map of this duty, and when that changed.</summary>
    private (string Text, DateTime Since)? map;

    /// <summary>The player was in the duty already, so it isn't left just to try it again.</summary>
    private bool startedInside;
    private Routine? eating;
    private DateTime? dangerSince;
    private Dictionary<uint, int> bagsBefore = [];
    private readonly HashSet<(uint Job, uint Duty)> gearTried = [];
    private (int Have, int Most) tomestonesBefore;

    /// <summary>The places on the list of everything that was asked for at once, the current one first.</summary>
    private IReadOnlyList<int> together = [];

    /// <summary>The game didn't take several at once, so it isn't tried again.</summary>
    private bool oneByOne;
    private int queuedWith;

    /// <summary>Something else that keeps the character from going on.</summary>
    private readonly BusyWatch busy = new();
    private readonly AutoRetainer retainers = new();
    private Routine? tidying;
    private DateTime? waitingSince;
    private DateTime wearAgain;

    /// <summary>The player left the duty during a pause.</summary>
    private bool wentOut;

    /// <summary>A gearset to put back on after a stop, because crafting changed it, and until when that is tried.</summary>
    private (int Gearset, DateTime Until, ulong Character) wearBack;

    public Session(Configuration config, Catalog catalog, PathLibrary paths, Navigation navigation, BossMod bossMod, Rotation rotation, RunHistory history, Messenger messenger, Learned learned)
    {
        this.config = config;
        this.messenger = messenger;
        this.learned = learned;
        this.history = history;
        this.catalog = catalog;
        this.paths = paths;
        this.navigation = navigation;
        this.bossMod = bossMod;
        this.rotation = rotation;
        this.world = new World(bossMod);
        this.character = new Character(navigation, bossMod, rotation, this.world);
        this.errands = new Errands(navigation, this.character);
        this.entrances = new Entrances(config, catalog, this.errands);
        this.Team = new Team(config);
        this.ChoreBook = new ChoreBook(config, this.errands, navigation);
        Svc.DutyState.DutyCompleted += this.OnCompleted;
        Svc.DutyState.DutyRecommenced += this.OnRecommenced;
    }

    public Stage Stage { get; private set; }

    public bool IsRunning => this.Stage != Stage.Idle;

    public string Status { get; private set; } = "Nothing is running";

    /// <summary>Nothing happens until it is resumed. The game goes on, of course.</summary>
    public bool IsPaused { get; private set; }

    public bool IsInDuty => this.Stage == Stage.InDuty;

    /// <summary>Whether a leader of a team walks along a path right now, also while it is paused.</summary>
    public bool IsLeading => this.Team.Role == TeamRole.Leader && this.driver is PathDriver;

    /// <summary>Where the walk across a board of the Crucible leads next, or null.</summary>
    public CrucibleStop? BoardGoal => (this.driver as CrucibleDriver)?.Goal;

    /// <summary>The path in use and the place in it, or null.</summary>
    public PathDriver? PathDriver => this.driver as PathDriver;

    public RunPlan? Plan => this.plan;

    public PlanEntry? Entry => this.entry;

    public DutyInfo? Duty { get; private set; }

    public DriveMode? Drive { get; private set; }

    public World World => this.world;

    public ChoreBook ChoreBook { get; }

    public Team Team { get; }

    public LogBook Log { get; } = new();

    /// <summary>How far the runs came since the last start, at best.</summary>
    public Milestones Reached { get; private set; }

    /// <summary>Since the last start.</summary>
    public int TimesStuck { get; private set; }

    /// <summary>Since the last start.</summary>
    public int Defeats { get; private set; }

    /// <summary>When it was started the last time, by the clock of the log.</summary>
    public DateTime StartedAt { get; private set; }

    /// <summary>Why this list can't be started, or null.</summary>
    /// <param name="isBare">Without chores, as for another plugin, which then knows right away what is wrong.</param>
    public string? FindProblem(IReadOnlyList<PlanEntry> entries, bool isBare = false)
    {
        if (this.IsRunning)
            return "Something is running already.";
        if (entries.Count == 0)
            return "Add a duty or a roulette first.";
        if (this.FindPluginProblem() is { } problem)
            return problem;
        if (Player.InDuty)
            return "You are in a duty. Leave it first, or let Tireless Duty play it from here.";
        foreach (var candidate in entries)
        {
            if (!this.bossMod.IsAvailable && this.catalog.Duty(candidate.Id) is { Kind: DutyKind.Lesson } lesson && candidate.Mode == EntryMode.Lesson &&
                Lessons.KindOf(lesson.TerritoryId) == LessonKind.Tactical)
                return $"{lesson.Name} is only about dodging, which needs Tireless Boss or BossMod.";
            if (candidate is { IsRoulette: true, OnlyForBonus: true } && !Catalog.HasBonus((byte)candidate.Id))
                continue;
            // With all jobs done there is nothing to do, which is no problem.
            if (candidate is { IsLeveling: true, AllJobs: true } && Catalog.NextJob(candidate) is null)
                continue;
            if (candidate.IsWeekly && Player.WeeklyTomestones is { Most: > 0 } week && week.Have >= week.Most)
                continue;
            if (this.catalog.FindProblem(this.catalog.Fit(candidate)) is { } reason)
                return reason;
            if (isBare && this.FindPathProblem(candidate) is { } unknown)
                return unknown;
        }

        return isBare && Player.WorstGear() == 0 ? "Some of your gear is broken. Have it repaired first." : null;
    }

    /// <summary>Starts a list. Returns why it can't, or null.</summary>
    public string? Start(IReadOnlyList<PlanEntry> entries, StopRules rules, SessionOptions? how = null)
    {
        if (this.FindProblem(entries, how is { Bare: true }) is { } problem)
            return problem;

        this.Begin([.. entries], rules, how ?? new SessionOptions { Loot = this.config.Loot, Leave = this.config.Leave });
        this.DoChores(ChoreTime.Before, () => this.Go(Stage.Preparing));
        return null;
    }

    /// <summary>Does a single chore right now. Returns why it can't, or null.</summary>
    public string? Do(ChoreKind kind) => this.Do([kind]);

    /// <summary>Does several chores one after the other, as far as they are needed by then.</summary>
    public string? Do(IReadOnlyList<ChoreKind> kinds)
    {
        if (this.IsRunning)
            return "Something is running already.";
        if (Player.InDuty || !Player.IsLoggedIn)
            return "That isn't possible here.";
        var wanted = this.ChoreBook[kinds[0]];
        if (kinds.Count == 1)
        {
            if (wanted.FindProblem() is { } problem)
                return problem;
            if (!wanted.IsNeeded())
                return $"{wanted.Title}: there is nothing to do.";
        }

        this.Begin([], new StopRules(), new SessionOptions());
        this.chores = new Queue<Chore>(kinds.Select(x => this.ChoreBook[x]));
        this.afterwards = () => this.Stop(this.lastProblem ?? (kinds.Count == 1 ? $"{wanted.Title}: done." : "All done."));
        this.Go(Stage.Chores);
        return null;
    }

    /// <summary>Plays the duty the player is in already. Returns why it can't, or null.</summary>
    /// <param name="step">Where to begin on the path. Without it that is the closest step.</param>
    /// <param name="path">The path to walk, whatever else would be done here.</param>
    public string? StartHere(int? step = null, DutyPath? path = null)
    {
        if (this.IsRunning)
            return "Something is running already.";
        if (!Player.InDuty || this.catalog.Duty(Player.CurrentDuty) is not { } duty)
            return "You aren't in a duty that Tireless Duty knows.";
        if (this.FindPluginProblem() is { } problem)
            return problem;

        var found = duty.Kind == DutyKind.DeepDungeon ? EntryMode.DeepDungeon : Player.Companions().Count > 0 ? EntryMode.Matched : duty.HasSupport ? EntryMode.Support : EntryMode.Unrestricted;
        this.Begin([PlanEntry.Duty(duty.Id, found)], new StopRules(), new SessionOptions { Loot = this.config.Loot, Leave = this.config.Leave });
        this.entry = this.plan!.Entries[0];
        this.firstStep = step;
        this.givenPath = path;
        this.startedInside = true;
        this.Go(Stage.InDuty);
        return null;
    }

    /// <summary>Comes along into a duty that the leader of the team queues for. Returns why it can't, or null.</summary>
    public string? Join(PlanEntry wanted)
    {
        if (this.IsRunning)
            return "Something is running already.";
        if (this.FindPluginProblem() is { } problem)
            return problem;
        this.Begin([wanted], new StopRules { FreeSlots = 0, Failures = 1 }, new SessionOptions { Loot = this.config.Loot, IsMember = true });
        this.Go(Stage.Preparing);
        return null;
    }

    /// <summary>For a member of a team: leaves the duty without finishing it, or doesn't go there in the first place.</summary>
    public void GiveUp(string reason)
    {
        if (!this.options.IsMember)
            return;
        if (this.Stage is Stage.Preparing or Stage.Errand or Stage.Queueing)
        {
            this.Stop(reason);
            return;
        }

        if (this.Stage != Stage.InDuty || this.completed)
            return;
        this.navigation.Stop();
        this.character.WalkForward(false);
        this.lastProblem = reason;
        this.Go(Stage.Leaving);
    }

    /// <summary>For a member of a team. What it does on its own goes on.</summary>
    public void StopComingAlong(string reason)
    {
        if (this.options.IsMember)
            this.Stop(reason);
    }

    /// <summary>For a member of a team without a connection. In a duty it stays with the others, but it doesn't wait for another one.</summary>
    public void LoseLeader()
    {
        if (this.Stage is Stage.Preparing or Stage.Errand or Stage.Queueing)
            this.StopComingAlong("Stopped, because the leader is gone.");
    }

    public void Stop(string reason)
    {
        if (!this.IsRunning)
            return;
        // A single chore of the leader is nobody else's business.
        if (this.plan is { Entries.Count: > 0 })
            this.Team.Send(TeamTopic.Stop);
        var isWorthTelling = !this.wasTold && reason != ByPlayer && this.plan is { Entries.Count: > 0 } && !this.options.IsMember && !this.options.Bare;
        // Only a queue that was started from here.
        if (this.Stage == Stage.Queueing && this.submitted && DutyFinder.State is not (ClientQueue.None or ClientQueue.InContent))
            DutyFinder.Withdraw();
        // The crafters.
        var changedJob = this.Stage == Stage.Queueing && this.queuedWith > 0 && Player.JobId is >= 8 and <= 15 && !Gearsets.IsWorn(this.queuedWith);
        this.Release();
        if (changedJob)
            this.wearBack = (this.queuedWith, DateTime.UtcNow + WearBackLimit, Svc.PlayerState.ContentId);
        this.IsPaused = false;
        this.Stage = Stage.Idle;
        this.Status = reason;
        this.Write(reason);
        Chat.Say(reason);
        if (isWorthTelling)
            this.messenger.Send(reason);
    }

    /// <summary>The same error comes again and again. Outside there is more that still works than inside.</summary>
    public void GiveUpAfterErrors()
    {
        const string Problem = "Something went wrong several times. The Dalamud log has the details.";
        if (this.Stage != Stage.InDuty || this.completed || !this.MayLeave())
        {
            this.Stop(Problem);
            return;
        }

        this.navigation.Stop();
        this.character.WalkForward(false);
        this.lastProblem = Problem;
        this.Write(Problem, true);
        this.Go(Stage.Leaving);
    }

    /// <summary>Whether a duty that doesn't work may be left. Never one with other players, or one that the player went into.</summary>
    private bool MayLeave() => this.options.Leave && !this.startedInside && this.mode != EntryMode.Matched;

    public void Pause(bool on)
    {
        if (!this.IsRunning || on == this.IsPaused)
            return;
        this.IsPaused = on;
        if (!on && this.wentOut && Player.InDuty && this.Stage is (Stage.InDuty or Stage.Finishing or Stage.Leaving))
        {
            this.Stop("Stopped, because you went into another duty during the pause.");
            return;
        }

        this.wentOut = false;
        if (on)
            this.pausedAt = DateTime.UtcNow;
        else
            this.paused += DateTime.UtcNow - this.pausedAt;
        this.character.Rest(on);
        if (this.Stage == Stage.InDuty)
            this.rotation.Set(!on);
        if (!on)
            return;
        this.entrances.DeepDungeon.Forget();
        // Crafting would be in the way when the player wants to accept.
        if (this.Stage == Stage.Queueing)
            this.EndWaiting();
        this.errands.Interrupt();
        this.bossMod.SetMoving(false);
    }

    /// <summary>The time for routines, which stands still during a pause.</summary>
    private DateTime Clock => DateTime.UtcNow - this.paused;

    /// <summary>Asks the game who can come along with Trust. Returns why it can't, or null.</summary>
    public string? ReadScions()
    {
        if (this.IsRunning)
            return "Something is running already.";
        if (Player.InDuty || !Player.IsLoggedIn)
            return "That isn't possible here.";
        this.Begin([], new StopRules(), new SessionOptions());
        this.work = new Routine(this.entrances.ReadScions());
        this.Status = "Asking the game for the Scions";
        this.afterwards = () =>
        {
            var problem = this.work?.Problem;
            if (problem is null)
            {
                this.config.KnownScions = [.. this.entrances.Scions.Select(x => x.Name).Order()];
                this.config.Save();
            }

            this.Stop(problem ?? $"Found {this.config.KnownScions.Count} Scions.");
        };
        this.Go(Stage.Errand);
        return null;
    }

    public void Update()
    {
        this.Team.Update(this);
        if (!this.IsRunning)
        {
            this.WearBack();
            return;
        }

        if (Player.InDuty && this.Stage is (Stage.Preparing or Stage.Errand or Stage.Chores))
            this.entrances.DeepDungeon.ForgetDone();
        if (this.IsPaused && Svc.ClientState.IsLoggedIn)
        {
            this.wentOut |= !Player.InDuty;
            return;
        }

        if (!Svc.ClientState.IsLoggedIn && this.chore is not { ChangesCharacter: true })
        {
            this.Stop("Stopped, because you logged out.");
            return;
        }

        if (Svc.ClientState.IsLoggedIn && this.chore is not { ChangesCharacter: true } && Svc.PlayerState.ContentId is not 0 and var now && now != this.startedAs)
        {
            this.Stop("Stopped, because this is another character than the one it was started with.");
            return;
        }

        this.finder.Update();
        switch (this.Stage)
        {
            case Stage.Preparing:
                this.Prepare();
                break;
            case Stage.Errand:
                this.RunErrand();
                break;
            case Stage.Queueing:
                this.Queue();
                break;
            case Stage.InDuty:
                this.Play();
                break;
            case Stage.Finishing:
                this.Finish();
                break;
            case Stage.Leaving:
                this.Leave();
                break;
            case Stage.Chores:
                this.RunChores();
                break;
        }
    }

    public void Dispose()
    {
        Svc.DutyState.DutyCompleted -= this.OnCompleted;
        Svc.DutyState.DutyRecommenced -= this.OnRecommenced;
        if (this.IsRunning)
            this.Stop("Stopped, because Tireless Duty was switched off.");
        this.Team.Dispose();
        this.finder.Dispose();
    }

    private string? FindPluginProblem() =>
        this.navigation.FindProblem() ?? (this.navigation.IsUsedByOthers ? "Tireless Navigation is walking somewhere already. Wait for it, or stop it." : null);

    private void Begin(IReadOnlyList<PlanEntry> entries, StopRules rules, SessionOptions how)
    {
        this.options = how;
        this.startedAs = Svc.PlayerState.ContentId;
        this.plan = new RunPlan(entries, rules, DateTime.UtcNow);
        this.lastProblem = null;
        this.entrances.DeepDungeon.Forget();
        this.unfit.Clear();
        this.ownGearset = 0;
        this.endReason = null;
        this.ownFavorites = this.config.Crucible.List;
        this.wasTold = false;
        this.gearTried.Clear();
        this.startedInside = false;
        this.wearBack = default;
        this.oneByOne = false;
        this.failedDuties.Clear();
        this.forgiven = 0;
        this.Reached = Milestones.None;
        this.TimesStuck = this.Defeats = 0;
        this.StartedAt = DateTime.Now;
        this.Write("Started");
        this.turnsCamera = this.config.TurnCamera;
        if (this.turnsCamera)
            this.navigation.TurnCamera(true);
    }

    private void Prepare()
    {
        if (Player.IsLoading || Player.InDuty || !Player.IsReady || Player.InCombat)
        {
            this.Status = "Waiting until you are free";
            this.IsBusyTooLong(true);
            return;
        }

        this.EndTidying();
        if (this.endReason is { } known)
        {
            this.EndPlan(known);
            return;
        }

        var choice = this.plan!.Next(this.Facts());
        if (choice.Again is { } later)
        {
            this.Status = $"Trying the rest of the list again in {Math.Max((later - DateTime.UtcNow).TotalMinutes, 0):0.#} min";
            return;
        }

        if (choice.Entry is not { } next)
        {
            this.EndPlan(this.lastProblem is null ? choice.Reason : $"{choice.Reason} {this.lastProblem}");
            return;
        }

        if (!this.options.IsMember)
            next = this.ChooseGearset(next);
        if (this.Team.Role == TeamRole.Leader && (next.IsOpen || next.Mode is not (EntryMode.Matched or EntryMode.Unrestricted)))
        {
            this.Skip(next, "A team can only play with a real or an unrestricted party.");
            return;
        }

        if (this.Team.FindDelay() is { } delay)
        {
            this.Status = delay;
            return;
        }

        // Whether the party can go is up to its leader.
        if (!this.options.IsMember && this.catalog.FindProblem(next) is { } problem)
        {
            // The rest of the list may still work.
            this.Refuse(next, problem);
            return;
        }

        if (this.FindWayProblem(next) is { } unknown)
        {
            this.Refuse(next, unknown);
            return;
        }

        if (next.Mode == EntryMode.Crucible)
            this.UseFavorites(next.Favorites.Length > 0 ? next.Favorites : this.ownFavorites!);

        if (next.Gearset > 0 && !Gearsets.IsWorn(next.Gearset))
        {
            this.StartErrand(this.errands.Wear(next.Gearset), $"Changing to gearset {next.Gearset}", next);
            return;
        }

        if (Player.WorstGear() == 0)
        {
            this.Stop("Stopped, because some of your gear is broken. See a mender, or switch on repairs under Chores.");
            return;
        }

        if (next.IsOpen)
        {
            if ((next.IsWeekly ? this.ResolveTomestones(next) : this.ResolveLeveling(next)) is not { } best)
                return;
            next = best;
        }

        this.entry = next;
        // Other gear than that of the gearset was put on, like the stone of a job. Changing back would take the job away.
        this.queuedWith = Gearsets.IsWorn(Gearsets.Current) ? Gearsets.Current : 0;
        this.waitingSince = null;
        this.together = this.config.QueueTogether && !this.oneByOne && !this.options.IsMember && this.Team.Role == TeamRole.Alone
            ? this.plan.Together(this.Facts(), x => this.catalog.Duty(x.Id) is { IsHighEnd: false } && this.catalog.FindProblem(x) is null)
            : [];
        this.submitted = false;
        this.queue = new QueueMachine(new QueueOptions
        {
            // With NPCs nobody else is asked.
            AutoAccept = this.config.AutoAccept || this.options.IsMember || next.Mode is not (EntryMode.Matched or EntryMode.Unrestricted),
            AcceptDelay = TimeSpan.FromSeconds(next.Mode == EntryMode.Matched ? this.config.AcceptDelay : 1),
            LongestWait = TimeSpan.FromMinutes(next.Mode == EntryMode.Matched && !this.options.IsMember ? this.config.LongestWait : 0),
            OnlyAccepts = this.options.IsMember,
        });
        if (this.Team.Role == TeamRole.Leader)
            this.Team.Enter(next);
        this.queuedAt = DateTime.UtcNow;
        this.Write($"Queueing for {string.Join(", ", this.Others().Select(x => this.catalog.Name(x)).Prepend(this.catalog.Name(next)))}");
        this.Go(Stage.Queueing);
    }

    /// <summary>The duty for the level the character has now. Null when there is none, or when something has to happen first.</summary>
    private PlanEntry? ResolveLeveling(PlanEntry leveling)
    {
        if (leveling.UntilLevel > 0 && Player.Level >= Math.Min(leveling.UntilLevel, Player.MostLevel))
        {
            // The plan looked at the level already, so this is only the moment until the game shows the one of a new job.
            return null;
        }

        var level = Player.Level;
        // Trust starts later than Duty Support, which fills the time until then.
        var mode = leveling.Mode == EntryMode.Trust && level < Leveling.FirstTrustLevel ? EntryMode.Support : leveling.Mode;
        if (mode == EntryMode.Trust)
        {
            if (this.entrances.Scions.Count == 0)
            {
                this.StartErrand(Step.Do(this.entrances.ReadScions()), "Looking at the levels of the Scions", leveling);
                return null;
            }

            // With the party the game proposes the highest ones come along.
            level = CompanionRules.LevelOf(this.entrances.Scions, Player.Role, level, this.config.Trust, this.config.TrustMembers);
        }

        if (this.NeedsGear(leveling, mode, level))
            return null;
        var best = this.config.LevelFastest
            ? Leveling.ChooseFastest(this.catalog.Duties, mode, level, Player.ItemLevel, this.CanPlay, this.history.Runs)
            : Leveling.Choose(this.catalog.Duties, mode, level, Player.ItemLevel, this.CanPlay);
        if (best is null)
        {
            this.Refuse(leveling, "No duty for this level is unlocked, has a path and fits the gear.");
            return null;
        }

        return PlanEntry.Duty(best.Id, mode);
    }

    /// <summary>The player walks through a dungeon without a path. That doesn't work when nobody is there, or when more is to follow.</summary>
    private string? FindWayProblem(PlanEntry next) =>
        !this.options.IsMember && (this.options.IsAlone || this.options.Bare || this.plan!.Entries.Count > 1 || next.Runs > 1 || next.EndsWithGoal) ? this.FindPathProblem(next) : null;

    private string? FindPathProblem(PlanEntry next) =>
        !next.IsOpen && next.Mode is not EntryMode.Matched && this.catalog.Duty(next.Id) is { Kind: DutyKind.Dungeon } dungeon && this.paths.Find(dungeon.TerritoryId, Player.JobId) is null
            ? this.paths.Explain(dungeon.Name)
            : null;

    /// <summary>False while the rest of the list only waits to be tried again, and the player may do something else.</summary>
    private bool IsDue => this.endReason is not null || this.plan!.Next(this.Facts()).Again is null;

    /// <summary>
    /// Closes forgotten windows after a while, and stops when that doesn't help either. To be called for as long as the character has to be free.
    /// </summary>
    /// <param name="isPreparing">Whether the list is asked first if it is the turn of anything.</param>
    /// <returns>True when it was stopped.</returns>
    private bool IsBusyTooLong(bool isPreparing = false)
    {
        var isBusy = !Player.IsReady && !Player.IsLoading && !Player.InDuty && !Player.InCombat && !Player.InCutscene && (!isPreparing || this.IsDue) && !this.retainers.IsBusy;
        if (!isBusy)
            this.EndTidying();
        else if (!Player.IsDead && this.tidying?.Update(this.Clock) == true)
            this.tidying = null;
        switch (this.busy.Update(this.Clock, isBusy, !Player.IsDead))
        {
            case BusyAdvice.CloseWindows:
                this.Write("Something keeps you busy, so open windows are closed");
                this.tidying = new Routine([this.errands.CloseWindows()]);
                return false;
            case BusyAdvice.GiveUp:
                this.Stop($"Stopped, because you were busy with something else for {BusyWatch.Limit.TotalMinutes:0} minutes.");
                return true;
            default:
                return false;
        }
    }

    private void EndTidying()
    {
        this.busy.Update(this.Clock, false);
        this.tidying?.Dispose();
        this.tidying = null;
    }

    private bool CanPlay(DutyInfo duty) => this.failedDuties.GetValueOrDefault(duty.Id) < TriesPerDuty && this.catalog.IsUnlocked(duty) && this.paths.Find(duty.TerritoryId, Player.JobId) is not null;

    private PlanEntry? ResolveTomestones(PlanEntry weekly)
    {
        if (TomestoneSource.Choose(this.catalog.Duties, Player.Level, Player.ItemLevel, this.CanPlay, DateTime.UtcNow, this.history.Runs) is { } best)
            return PlanEntry.Duty(best.Id, EntryMode.Support);
        this.Refuse(weekly, "No dungeon with Duty Support that gives limited tomestones is unlocked, has a path and fits the gear.");
        return null;
    }

    /// <summary>When a better duty only asks for better gear, that comes first. Once for each duty and job, since it may not work.</summary>
    private bool NeedsGear(PlanEntry leveling, EntryMode mode, int level)
    {
        if (!this.config.GearForLevel || this.options.Bare)
            return false;
        var now = Leveling.Choose(this.catalog.Duties, mode, level, Player.ItemLevel, this.CanPlay);
        var next = Leveling.Choose(this.catalog.Duties, mode, level, int.MaxValue, this.CanPlay);
        if (next is null || next.RequiredItemLevel <= Player.ItemLevel || now is not null && now.RequiredLevel >= next.RequiredLevel || !this.gearTried.Add((Player.JobId, next.Id)))
            return false;
        this.Write($"{next.Name} needs item level {next.RequiredItemLevel}, and yours is {Player.ItemLevel}");
        this.StartErrand(Step.Do(new BuyGearRoutine(this.config, this.errands, this.ChoreBook[ChoreKind.Gear]).Run(next.RequiredItemLevel)), $"Looking for gear for {next.Name}", null);
        return true;
    }

    /// <summary>The entry with the gearset to play it with. Whoever changed the job for one entry has their own back for the next.</summary>
    private PlanEntry ChooseGearset(PlanEntry next)
    {
        var fitting = this.catalog.Fit(next, this.unfit);
        if (fitting.Gearset == 0 && this.ownGearset > 0)
            return next with { Gearset = this.ownGearset };
        if ((next.AllJobs || next.AsNeeded) && fitting.Gearset > 0 && this.ownGearset == 0 && !Gearsets.IsWorn(fitting.Gearset))
            this.ownGearset = Gearsets.Current;
        // A gearset that the player gave to an entry stays on, as it always did.
        else if (!next.AllJobs && !next.AsNeeded && next.Gearset > 0)
            this.ownGearset = 0;
        return fitting;
    }

    private void UseFavorites(string name)
    {
        var crucible = this.config.Crucible;
        if (name == crucible.List)
            return;
        if (crucible.Use(name))
            this.Write($"Using the list {name}");
        else
            this.Write($"There is no list {name} for the Crucible anymore, so {crucible.List} stays in use.", true);
    }

    /// <param name="reason">The entry that is left out when it doesn't work, or null.</param>
    private void StartErrand(Step step, string status, PlanEntry? reason)
    {
        this.work = new Routine([step]);
        this.Status = status;
        this.afterwards = () =>
        {
            var problem = this.work?.Problem;
            this.work = null;
            if (problem is not null && reason is not null)
                this.Refuse(reason, problem);
            else if (problem is not null)
                this.Write(problem, true);
            this.Go(Stage.Preparing);
        };
        this.Go(Stage.Errand);
    }

    private void RunErrand()
    {
        if (this.work?.Update(this.Clock) != false)
            this.afterwards!();
    }

    private void DoChores(ChoreTime time, Action next)
    {
        this.chores = this.options.Bare ? [] : this.ChoreBook.Due(time, this.options.IsMember ? this.runsWithTeam : this.plan!.Completed + this.plan.Failed);
        // The Crucible and the deep dungeons are entered where the last run of them ends, so going home in between only costs time.
        if (time == ChoreTime.Between && this.plan!.Next(this.Facts()).Entry?.Mode is EntryMode.Crucible or EntryMode.DeepDungeon)
            this.chores = new Queue<Chore>(this.chores.Where(x => x is not HomeChore));
        this.afterwards = next;
        this.Go(Stage.Chores);
    }

    private void RunChores()
    {
        if (this.work is { } current)
        {
            this.Status = this.chore!.Status;
            if (!current.Update(this.Clock))
                return;
            if (current.Problem is { } problem)
            {
                this.lastProblem = problem;
                this.Write($"{this.chore.Title}: {problem}", true);
            }

            this.work = null;
            this.chore = null;
        }

        if (Player.IsLoading || !Player.IsReady)
        {
            this.Status = "Waiting until you are free";
            this.IsBusyTooLong();
            return;
        }

        this.EndTidying();
        if (!this.chores.TryDequeue(out var next))
        {
            this.afterwards!();
            return;
        }

        this.chore = next;
        if (next.FindProblem() is { } reason)
        {
            this.Write($"{next.Title}: {reason}", true);
            this.chore = null;
            return;
        }

        if (!next.IsNeeded())
        {
            this.chore = null;
            return;
        }

        this.Write(next.Title);
        this.work = new Routine(next.Run());
    }

    /// <summary>Everything is done, so what comes last follows.</summary>
    private void EndPlan(string reason)
    {
        if (this.options.IsMember)
        {
            this.Stop("Ready for the next duty of the team.");
            return;
        }

        var own = this.ownGearset;
        this.ownGearset = 0;
        if (own > 0 && Gearsets.Exists(own) && !Gearsets.IsWorn(own))
        {
            // Comes back here afterwards, whatever the rules would say about the other job.
            this.endReason = reason;
            this.StartErrand(this.errands.Wear(own), $"Changing back to gearset {own}", null);
            return;
        }

        this.DoChores(ChoreTime.After, () => this.Stop(reason));
        if (this.options.Bare)
            return;
        this.chores.Enqueue(new EndChore(this.config));
        // The game may be closed by then.
        this.wasTold = true;
        this.messenger.Send(reason);
    }

    /// <summary>What was asked for along with the entry whose turn it is.</summary>
    private IEnumerable<PlanEntry> Others() => this.together.Skip(1).Select(x => this.plan!.Entries[x]);

    /// <summary>Chores and crafting in the queue. They end when the duty is ready.</summary>
    private void WaitUsefully()
    {
        if (DutyFinder.State is not (ClientQueue.Queued or ClientQueue.Pending) || this.entry!.Mode != EntryMode.Matched || this.options.IsMember)
        {
            if (DutyFinder.State is ClientQueue.Ready or ClientQueue.Accepted or ClientQueue.InContent)
                this.EndWaiting();
            return;
        }

        if (this.waitingSince is null)
        {
            this.waitingSince = DateTime.UtcNow;
            this.chores = this.options.Bare ? [] : this.ChoreBook.Due(ChoreTime.Waiting, 0);
        }

        // A queue that is over at once isn't worth it.
        if (DateTime.UtcNow - this.waitingSince < WorthWaiting)
            return;
        if (this.work is { } current)
        {
            if (!current.Update(this.Clock))
                return;
            if (current.Problem is { } problem)
                this.Write($"{this.chore!.Title}: {problem}", true);
            (this.work, this.chore) = (null, null);
        }

        if (Player.IsLoading || !Player.IsReady || !this.chores.TryDequeue(out var next) || !next.WorksInQueue || next is CraftChore && this.queuedWith == 0 || next.FindProblem() is not null || !next.IsNeeded())
            return;
        this.chore = next;
        this.work = new Routine(next.Run());
        this.Write($"While waiting: {next.Title}");
    }

    /// <summary>When someone declines, it starts over in the queue.</summary>
    private void EndWaiting()
    {
        this.chores = [];
        this.waitingSince = null;
        if (this.work is null)
            return;
        this.work.Dispose();
        (this.work, this.chore) = (null, null);
        this.navigation.Stop();
    }

    /// <summary>Artisan needs a moment to stop, so this is tried for a while.</summary>
    private void WearBack()
    {
        if (this.wearBack.Gearset == 0)
            return;
        if (DateTime.UtcNow > this.wearBack.Until || Svc.PlayerState.ContentId != this.wearBack.Character || Gearsets.IsWorn(this.wearBack.Gearset))
        {
            this.wearBack = default;
            return;
        }

        if (!Player.IsReady || Player.InDuty || DateTime.UtcNow < this.wearAgain)
            return;
        this.wearAgain = DateTime.UtcNow.AddSeconds(2);
        Gearsets.Wear(this.wearBack.Gearset);
    }

    /// <summary>Whether nothing is in the way of the duty. Puts the job back on that was queued with.</summary>
    private bool IsReadyToGo()
    {
        if (DutyFinder.State != ClientQueue.Ready || this.queuedWith == 0 || Gearsets.IsWorn(this.queuedWith))
            return true;
        if (Player.IsReady && DateTime.UtcNow >= this.wearAgain)
        {
            this.wearAgain = DateTime.UtcNow.AddSeconds(2);
            Gearsets.Wear(this.queuedWith);
        }

        return false;
    }

    /// <summary>With several duties the one that came up is only known inside.</summary>
    private void TakeWhatCameUp()
    {
        if (this.together.Count < 2)
            return;
        foreach (var index in this.together.Skip(1).Where(x => this.plan!.Entries[x].Id == Player.CurrentDuty))
        {
            this.plan!.Play(index);
            this.entry = this.plan.Entries[index];
        }
    }

    private void Queue()
    {
        this.WaitUsefully();
        if (this.entering is { IsDone: false } way)
            way.Update(this.Clock);
        // A penalty takes long enough for something else.
        if (this.queue!.Phase != QueuePhase.Submitting || this.options.IsMember || this.entry!.Mode == EntryMode.Matched && DutyFinder.PenaltyMinutes > 0)
            this.EndTidying();
        else if (this.IsBusyTooLong())
            return;

        var command = this.queue!.Update(new QueueSnapshot
        {
            Now = DateTime.UtcNow,
            Queue = DutyFinder.State,
            InDuty = Player.InDuty && !Player.IsLoading,
            IsLoading = Player.IsLoading,
            CanQueue = Player.IsReady && !Player.InCombat,
            PenaltyMinutes = this.entry!.Mode == EntryMode.Matched ? DutyFinder.PenaltyMinutes : 0,
            PopProblem = DutyFinder.FindPopProblem(this.entry, [.. this.Others().Select(x => x.Id)]),
            CanAccept = this.IsReadyToGo(),
            IsRegistering = this.entering is { IsDone: false },
            RegisterProblem = this.entering?.Problem,
        });

        switch (command)
        {
            case QueueCommand.Submit:
                this.submitted = true;
                foreach (var next in this.Others().Prepend(this.entry).Where(x => !x.IsRoulette))
                {
                    if (this.catalog.Duty(next.Id) is { TerritoryId: > 0 } duty)
                        this.navigation.BuildAhead(duty.TerritoryId);
                }

                if (Entrances.Has(this.entry.Mode))
                    this.entering = new Routine(this.entrances.Enter(this.entry, this.catalog.Duty(this.entry.Id)!));
                else
                    this.finder.Submit(this.entry, [.. this.Others().Select(x => x.Id)]);
                break;
            case QueueCommand.Accept:
                DutyFinder.Accept();
                break;
            case QueueCommand.Withdraw:
                DutyFinder.Withdraw();
                break;
        }

        var details = DutyFinder.Describe();
        this.Status = details.Length > 0 ? $"{this.queue.Status}. {details}" : this.queue.Status;
        if (this.chore is { } busy)
            this.Status += $". Meanwhile: {busy.Status}";
        switch (this.queue.Outcome)
        {
            case QueueOutcome.Entered:
                this.Reached |= Milestones.Queued;
                this.EndWaiting();
                this.TakeWhatCameUp();
                this.finder.Finish();
                this.EndEntering();
                if (this.options.OnlyQueue)
                {
                    this.Stop("You are in. The rest is up to you.");
                    return;
                }

                this.Go(Stage.InDuty);
                break;
            case QueueOutcome.CancelledByPlayer:
                this.Stop(this.queue.Problem!);
                break;
            case QueueOutcome.Failed:
                this.EndWaiting();
                this.finder.Finish();
                this.EndEntering();
                if (this.together.Count > 1 && this.queue.WasRefused)
                {
                    this.oneByOne = true;
                    this.Write("The game didn't take several duties at once, so they are asked for one by one", true);
                    this.Go(Stage.Preparing);
                    break;
                }

                // The others still wait for it.
                this.Team.Send(TeamTopic.Leave);
                // Leveling with all jobs goes on with the others.
                if (this.plan!.Current is { AllJobs: true } all)
                    this.Refuse(all with { Gearset = this.queuedWith > 0 ? this.queuedWith : Gearsets.Current }, this.queue.Problem!);
                else if (this.queue.MayWorkLater && this.together.Count < 2 && !this.options.Bare && !this.options.IsMember)
                    this.SetAside(this.entry!, this.queue.Problem!);
                else
                    this.Skip(this.entry, this.queue.Problem!, this.together);
                // Crafting may have changed the job, and the rest of the list is judged by it.
                if (this.queuedWith > 0 && !Gearsets.IsWorn(this.queuedWith))
                    this.StartErrand(this.errands.Wear(this.queuedWith), $"Changing to gearset {this.queuedWith}", null);
                else
                    this.Go(Stage.Preparing);
                break;
        }
    }

    private void Play()
    {
        if (Player.IsLoading)
        {
            this.PathDriver?.Loads();
            return;
        }

        if (!Player.InDuty)
        {
            // Some duties send everyone out by themselves.
            if (this.completed || this.driver?.IsLeaving == true)
                this.RunDone();
            else if (this.isTimeUp && this.driver?.LeftProblem is null)
                this.RunFailed("The time for the duty was up.");
            else
                this.Stop(this.driver?.LeftProblem ?? "Stopped, because you left the duty.");
            return;
        }

        if (this.completed)
        {
            this.navigation.Stop();
            this.Go(Stage.Finishing);
            return;
        }

        if (this.driver is null && !this.EnterDuty())
            return;

        if (this.options.IsMember && this.Drive == DriveMode.Path && !this.Team.IsLed)
        {
            this.Write("The leader doesn't walk along a path anymore, so this character follows the party.");
            this.UseFollow();
        }

        if (this.HandleDeath())
            return;

        // The ring at the entrance is closed until everyone is there.
        if (this.driver is not LessonDriver && !this.IsOpen())
        {
            this.Status = "Waiting for the duty to start";
            return;
        }

        if (this.navigation.MapStatus() is { } map && this.Drive != DriveMode.HandsOff && !Player.InCombat)
        {
            this.Status = map;
            this.rotation.Update();
            this.bossMod.Update();
            if (this.map?.Text != map)
                this.map = (map, DateTime.UtcNow);
            else if (DateTime.UtcNow - this.map?.Since > MapLimit)
                this.GiveUpWay("There is still no map of this duty.", false);
            return;
        }

        this.map = null;
        if (Player.DutySecondsLeft is { } secondsLeft)
            this.isTimeUp = secondsLeft < TimeIsUp;
        this.RollLoot();
        this.rotation.Update();
        this.bossMod.Update();
        this.bossMod.UpdatePositional();
        this.bossMod.UpdateRange(Player.InCombat && !this.world.InBossFight ? this.world.Attackers : 0);
        this.Observe();
        this.Watch();
        if (this.Recovers() || this.AvoidsDanger())
            return;
        if (this.GoesAfterEnemies())
            return;
        this.driver!.Update();
        this.bossMod.SetMoving(this.driver is LessonDriver lesson ? lesson.IsDodging && !this.navigation.IsWalking : Player.InCombat && this.Drive != DriveMode.HandsOff && !this.navigation.IsWalking);
        this.Status = this.driver.Status;
        if (this.navigation.TakeNews() is { } news && news != this.lastNews)
        {
            this.lastNews = news;
            this.Write($"No way yet: {news}");
        }

        this.TellAboutCoffers();
        if (this.driver.Problem is { } problem)
            this.GiveUpWay(problem, this.driver is PathDriver);
    }

    /// <summary>The character can't go on by itself.</summary>
    /// <param name="isPath">Whether the path is to blame.</param>
    private void GiveUpWay(string problem, bool isPath)
    {
        this.map = null;
        this.Write(problem, true);
        this.pathFailed = isPath;
        if (this.mode == EntryMode.Matched)
        {
            // Nobody is left behind because of a path.
            this.UseHandsOff(problem + " Please walk on yourself. Tireless Duty goes on fighting.");
            return;
        }

        var why = $"{problem} {this.navigation.DescribeFailure()}".TrimEnd();
        // The next try goes another way with what was learned, or something else on the list still works. Standing here helps nobody.
        if (this.MayLeave())
        {
            this.lastProblem = why;
            this.Go(Stage.Leaving);
            return;
        }

        this.Stop($"Stopped: {why}");
    }

    /// <summary>Walks up to an enemy when nothing has been hurt in the fight for a while. Returns true while it does.</summary>
    private bool GoesAfterEnemies()
    {
        if (this.PathDriver is null && this.driver is not ArenaDriver || !Player.InCombat)
        {
            this.fight.Observe(DateTime.UtcNow, false, false, 0);
            this.EndChase();
            return false;
        }

        var enemies = World.Enemies(60).Where(x => x.StatusFlags.HasFlag(StatusFlags.InCombat)).ToList();
        var isFar = enemies.All(x => Vector3.Distance(x.Position, Player.Position) - x.HitboxRadius > OutOfReach);
        if (!this.fight.Observe(DateTime.UtcNow, enemies.Count > 0, enemies.Any(this.world.IsBoss), enemies.Sum(x => (long)x.CurrentHp), isFar) || !Player.IsReady || this.bossMod.IsInDanger)
        {
            this.EndChase();
            return false;
        }

        if (!this.isChasing)
            this.Write($"Nothing hits {enemies[0].Name.TextValue}, so the character walks up to it");
        this.isChasing = true;
        this.character.Attack(enemies[0]);
        this.bossMod.SetMoving(!this.navigation.IsWalking);
        this.Status = "Walking up to an enemy that nobody hits";
        return true;
    }

    private void EndChase()
    {
        if (!this.isChasing)
            return;
        this.isChasing = false;
        this.navigation.Stop();
    }

    /// <summary>The ring closes again after a defeat. Nobody tells that it is open in a duty that was joined late.</summary>
    private bool IsOpen()
    {
        // The driver of a deep dungeon tries again by itself when a way is closed.
        if (Svc.DutyState.IsDutyStarted || Player.InCombat || this.driver is DeepDungeonDriver)
        {
            this.closedSince = null;
            return true;
        }

        this.closedSince ??= DateTime.UtcNow;
        return DateTime.UtcNow - this.closedSince >= StartLimit ||
               Player.Companions().Any(x => Vector3.Distance(x.Position, Player.Position) > Entrance);
    }

    private bool EnterDuty()
    {
        if (this.catalog.Duty(Player.CurrentDuty) is not { } duty)
        {
            if (DateTime.UtcNow - this.stageSince > TimeSpan.FromSeconds(30))
                this.Stop("Stopped, because Tireless Duty doesn't know this duty.");
            return false;
        }

        DutyPath? course = null;
        if (this.options.IsMember && !this.Team.TryFindCourse(duty.TerritoryId, out course) && this.Team.LeaderName is not null &&
            DateTime.UtcNow - this.stageSince < LeaderLimit)
        {
            this.Status = "Waiting for the leader";
            return false;
        }

        this.Duty = duty;
        this.mode = this.entry!.Mode;
        this.world.Route = this.entry.Route;
        this.character.EnterDuty();
        this.Reached |= Milestones.Entered;
        this.deaths = 0;
        this.wasDead = false;
        this.opponent = default;
        this.deathsKnown = this.bossMod.DeathCount;
        // Someone who lost here before eats first.
        this.recovery = this.config.LearnFromDefeats ? this.learned.Memory.CareIn(duty.Id) & Care.Eat : Care.None;
        this.recoverySince = default;
        this.bagsBefore = Bags.Counts();
        this.tomestonesBefore = Player.WeeklyTomestones;
        this.Write($"Entered {duty.Name}");
        this.rotation.Start(duty.Kind == DutyKind.Lesson);
        this.bossMod.Start(Player.Role, this.config);
        this.lastNews = null;
        this.map = null;
        this.isTimeUp = this.isChasing = false;
        this.enteredAt = DateTime.UtcNow;
        this.waited = this.queuedAt == default ? 0 : (int)(this.enteredAt - this.queuedAt).TotalSeconds;
        this.queuedAt = default;
        this.before = (Player.JobId, Player.Experience);

        // A member only ever walks where the leader does.
        var given = this.options.IsMember ? course : this.givenPath?.TerritoryId == duty.TerritoryId ? this.givenPath : null;
        var path = given is not null ? new StoredPath("", given, true) : this.options.IsMember ? null : this.paths.Find(duty.TerritoryId, Player.JobId);
        var isTeam = this.options.IsMember || this.Team.Role == TeamRole.Leader;
        // A team walks together. Without that, whoever isn't the tank follows.
        var company = !isTeam && this.mode == EntryMode.Matched && duty.PartySize > 1;
        this.Drive = DriveRules.Choose(new DriveFacts(duty.Kind, Player.Role, isTeam ? EntryMode.Unrestricted : this.mode, path is not null, company, this.config.LeadAsTank));
        if (given is not null)
            this.Drive = DriveMode.Path;
        else if (this.options.IsMember)
            this.Drive = DriveMode.Follow;
        this.Team.Lead(duty.TerritoryId, this.Drive == DriveMode.Path && duty.Kind is not (DutyKind.Crucible or DutyKind.DeepDungeon) ? path?.Path : null);
        var notes = path is { File.Length: > 0 } && !isTeam && this.config.RepairPaths ? this.learned.Memory.PathNotes(path.Id) : null;
        var isRisky = notes?.IsDangerous == true || this.config.LearnFromDefeats && this.learned.Memory.CareIn(duty.Id).HasFlag(Care.SmallPulls);
        var style = new RunStyle(this.mode == EntryMode.Unrestricted, !isRisky && this.PullsWallToWall(), this.options.Loot)
        {
            OnlyBossLoot = this.config.OnlyBossLoot,
            LootWithin = this.config.LootWithin,
            StandsStill = TimeSpan.FromSeconds(this.config.StuckAfter),
            ReturnSteps = this.config.StuckReturn,
        };
        switch (this.Drive)
        {
            case var _ when duty.Kind == DutyKind.Crucible:
                this.Drive = DriveMode.Path;
                this.driver = new CrucibleDriver(this.config.Crucible, duty, path?.Path, style, this.world, this.character, this.navigation, this.options.Leave,
                    () => this.completed = true);
                break;
            case var _ when duty.Kind == DutyKind.Lesson:
                this.Drive = DriveMode.Arena;
                this.driver = new LessonDriver(duty.TerritoryId, this.world, this.character, this.navigation, this.rotation, this.bossMod, () => this.completed = true);
                break;
            case var _ when duty.Kind == DutyKind.DeepDungeon && !this.options.IsMember:
                this.Drive = DriveMode.Path;
                this.driver = new DeepDungeonDriver(this.config.DeepDungeon, this.entry, duty, this.character, this.navigation, () => this.completed = true);
                break;
            case DriveMode.Path:
                var runner = new PathRunner(new PathCursor(path!.Path, style), isTeam ? this.Team.Pace() : null, notes);
                this.noted = notes is null ? null : (path.Id, notes, runner);
                this.pathFailed = false;
                if (this.firstStep is { } first)
                    runner.StartAt(first);
                else if (Svc.DutyState.IsDutyStarted)
                    runner.StartNear(Player.Position);
                this.driver = new PathDriver(runner, path.Path, this.world, this.character, !this.options.IsMember, this.mode == EntryMode.Matched, this.config.PullByHealer, style.WallToWall);
                this.Write($"Using the path {path.Path.Name}");
                break;
            case DriveMode.Follow:
                this.UseFollow();
                break;
            case DriveMode.Arena:
                this.driver = new ArenaDriver(this.navigation, this.character, TimeSpan.FromSeconds(this.mode == EntryMode.Matched ? this.config.PullDelay : 3));
                break;
            default:
                this.UseHandsOff(path is null
                    ? $"There is no path for {duty.Name}, so you have to walk yourself. Tireless Duty fights, and learns the way."
                    : "You lead as the tank, so you have to walk yourself. Tireless Duty fights.");
                break;
        }

        if (!this.bossMod.IsAvailable)
            this.Write("BossMod isn't installed, so nothing is dodged.");
        if (this.config.LearnPaths && path is null && duty.Kind == DutyKind.Dungeon && !Svc.DutyState.IsDutyStarted)
            this.learning = new PathRecorder(duty.TerritoryId, $"{duty.Name} (learned)");
        return true;
    }

    private bool PullsWallToWall() => this.mode switch
    {
        EntryMode.Matched => false,
        EntryMode.Unrestricted => this.config.UnrestrictedWallToWall,
        _ => this.config.WallToWall && (this.config.WallToWallJobs.Count == 0 || this.config.WallToWallJobs.Contains(Player.JobId)),
    };

    private void UseFollow()
    {
        this.navigation.Stop();
        this.character.WalkForward(false);
        this.Drive = DriveMode.Follow;
        this.driver = new FollowDriver(this.navigation, this.bossMod, this.world, this.character, this.config, this.options.Loot);
    }

    private void UseHandsOff(string reason)
    {
        this.navigation.Stop();
        this.character.WalkForward(false);
        // The others can't wait for the next step then.
        if (this.driver is PathDriver && this.Duty is { } duty)
            this.Team.Lead(duty.TerritoryId, null);
        this.Drive = DriveMode.HandsOff;
        this.driver = new HandsOffDriver(reason);
        Messenger.Show(reason);
        this.messenger.Send(reason);
    }

    /// <summary>What drops for a party has to be rolled on.</summary>
    private void RollLoot()
    {
        if (this.RollsLoot)
            this.lazyLoot.Update(this.config.Roll);
    }

    private bool RollsLoot => this.mode is EntryMode.Matched or EntryMode.Unrestricted && this.config.Roll != LootRoll.Nothing && LazyLoot.IsAvailable;

    /// <summary>Returns true while the character can't do anything.</summary>
    private bool HandleDeath()
    {
        if (!Player.IsDead)
        {
            this.wasDead = false;
            return false;
        }

        if (!this.wasDead)
        {
            this.wasDead = true;
            this.deaths++;
            this.Defeats++;
            this.eating?.Dispose();
            this.eating = null;
            this.deadSince = DateTime.UtcNow;
            this.navigation.Stop();
            this.Write(this.opponent.Name.Length > 0 ? $"Defeated by {this.opponent.Name}" : "Defeated", true);
            this.isExplained = false;
        }

        this.ExplainDefeat();
        // The path has to know where it happened.
        if (this.Drive == DriveMode.Path)
            this.driver!.Update();
        this.learning?.Observe(this.Look());
        this.Status = "Defeated. Waiting to get up";

        // In a deep dungeon nobody gets up alone, and the save depends on what is answered.
        var company = this.mode is EntryMode.Matched or EntryMode.DeepDungeon;
        if (!company && this.config.MostDeaths > 0 && this.deaths > this.config.MostDeaths)
        {
            this.lastProblem = $"You were defeated {this.deaths} times.";
            this.completed = false;
            this.Go(Stage.Leaving);
            return true;
        }

        // With other players only a raise is accepted, since they may still need the character where it is.
        var raised = Svc.Objects.LocalPlayer?.StatusList.Any(x => RaiseStatuses.Contains(x.StatusId)) == true;
        if (DateTime.UtcNow - this.deadSince > TimeSpan.FromSeconds(raised ? 2 : 6) && (raised || !company || this.mode == EntryMode.Matched && this.Team.AreAllDead()))
        {
            this.deadSince = DateTime.UtcNow;
            GameUi.Answer(true);
        }

        return true;
    }

    /// <summary>Remembers who won. Tireless Boss takes a moment to say why.</summary>
    private void ExplainDefeat()
    {
        if (this.isExplained || this.Duty is not { } duty)
            return;
        var reason = this.bossMod.DeathCount != this.deathsKnown ? this.bossMod.LastDeath : "";
        if (reason.Length == 0 && DateTime.UtcNow - this.deadSince < TimeSpan.FromSeconds(1.5))
            return;
        this.isExplained = true;
        this.deathsKnown = this.bossMod.DeathCount;
        if (reason.Length > 0)
            this.Write(reason, true);
        if (this.opponent.Id == 0)
            return;
        this.learned.Memory.Defeated(duty.Id, this.opponent.Id, this.opponent.Name, reason, DateTime.UtcNow);
        this.learned.Save();
        if (!this.config.LearnFromDefeats)
            return;
        this.recovery = this.learned.Memory.CareIn(duty.Id);
        this.recoverySince = default;
    }

    /// <summary>Notes how far it came, and whom it fights.</summary>
    private void Watch()
    {
        if (this.navigation.IsWalking)
            this.Reached |= Milestones.Walked;
        if (!Player.InCombat)
            return;
        this.Reached |= Milestones.Fought;
        if (this.world.InBossFight)
            this.Reached |= Milestones.FoughtBoss;
        if (World.Opponent() is { } enemy)
            this.opponent = (enemy.BaseId, enemy.Name.TextValue);
    }

    /// <summary>After a defeat: eats, and waits for the strong actions. Returns true while it does.</summary>
    private bool Recovers()
    {
        if (this.recovery == Care.None || Player.InCombat || !Player.IsReady && this.eating is null)
            return false;
        if (this.recoverySince == default)
        {
            this.recoverySince = DateTime.UtcNow;
            var eat = this.ChoreBook[ChoreKind.Eat];
            if (this.recovery.HasFlag(Care.Eat) && eat.FindProblem() is null && eat.IsNeeded())
                this.eating = new Routine(eat.Run());
        }

        if (this.eating is { } meal)
        {
            this.navigation.Stop();
            this.Status = "Eating before the next try";
            if (!meal.Update(this.Clock))
                return true;
            this.eating = null;
        }

        // Strangers don't wait.
        var left = this.mode == EntryMode.Matched || this.Drive == DriveMode.Follow || this.options.IsMember ? 0 : Cooldowns.SecondsLeft();
        if (left <= 0 || DateTime.UtcNow - this.recoverySince > RecoveryLimit)
        {
            this.recovery = Care.None;
            return false;
        }

        this.navigation.Stop();
        this.Status = $"Waiting until all actions are ready ({left:0} s)";
        return true;
    }

    /// <summary>Whether Tireless Boss has to get the character out of something first: after a fight, or on a way that goes through one.</summary>
    private bool AvoidsDanger()
    {
        // In a fight without a walk it moves the character anyway.
        var isFree = !Player.InCombat || this.bossMod.MayMove && this.driver is not LessonDriver && (this.navigation.IsWalking || this.dangerSince is not null);
        if (!isFree || !Player.IsReady || !this.bossMod.IsInDanger)
        {
            this.dangerSince = null;
            return false;
        }

        this.dangerSince ??= DateTime.UtcNow;
        // Something that stays forever must not hold the character forever.
        if (DateTime.UtcNow - this.dangerSince > DangerLimit)
            return false;
        this.navigation.Stop();
        this.bossMod.SetMoving(this.Drive != DriveMode.HandsOff);
        this.Status = "Getting out of something dangerous first";
        return true;
    }

    private void TellAboutCoffers()
    {
        if (this.character.TakeNews() is { } news)
            this.Write(news);
    }

    /// <summary>Returns true while there are coffers to open, or one can still show up.</summary>
    private bool OpensLastCoffers(TimeSpan waited)
    {
        if (this.leftovers is not { } search || !this.options.Loot || Player.IsDead || waited > LastCofferLimit)
            return false;
        var opens = false;
        if (search.Update(DateTime.UtcNow, Player.IsReady && !Player.InCombat, () => opens = this.character.OpenCoffer(SeesCoffers)))
        {
            this.leftovers = null;
            return false;
        }

        if (opens)
            this.lastCoffer = DateTime.UtcNow;
        else
            this.navigation.Stop();
        this.Status = opens ? "Opening the last coffers" : "Waiting for the last coffers";
        return true;
    }

    private void Finish()
    {
        if (Player.IsLoading)
            return;
        if (!Player.InDuty)
        {
            this.RunDone();
            return;
        }

        if (this.Duty?.Kind == DutyKind.Lesson && DateTime.UtcNow - this.stageSince < LessonEnds && (this.character.AnswerReward(true) || GameUi.AdvanceDialogue()))
            return;
        this.RollLoot();
        if (this.AvoidsDanger())
            return;
        var waited = DateTime.UtcNow - this.stageSince;
        var looks = this.OpensLastCoffers(waited);
        this.TellAboutCoffers();
        if (looks)
            return;

        // What was in the coffer shows up a moment later.
        if (this.RollsLoot && waited < RollLimit && (DateTime.UtcNow - this.lastCoffer < LootArrives || LazyLoot.IsOpen()))
        {
            this.navigation.Stop();
            this.Status = "Rolling on the loot";
            return;
        }

        this.navigation.Stop();
        if (waited < TimeSpan.FromSeconds(this.mode == EntryMode.Matched ? this.config.LeaveDelay : this.config.OwnLeaveDelay))
        {
            this.Status = "The duty is done. Leaving in a moment";
            return;
        }

        if (this.options.Leave)
        {
            this.Go(Stage.Leaving);
            return;
        }

        this.SaveLearned();
        this.Stop("The duty is done.");
    }

    private void Leave()
    {
        if (Player.IsLoading)
            return;
        if (!Player.InDuty)
        {
            if (this.completed)
                this.RunDone();
            else
                this.RunFailed(this.lastProblem ?? "The duty wasn't finished.");
            return;
        }

        this.Status = "Leaving the duty";
        if (DateTime.UtcNow - this.stageSince > LeaveLimit)
        {
            this.Stop("Stopped, because the game doesn't let you leave the duty.");
            return;
        }

        if (DateTime.UtcNow < this.nextLeave || Player.InCombat || !Player.IsReady && !Player.IsDead || !EventFramework.CanLeaveCurrentContent())
            return;
        this.nextLeave = DateTime.UtcNow.AddSeconds(5);
        EventFramework.LeaveCurrentContent();
    }

    private void RunDone()
    {
        this.SaveLearned();
        this.Reached |= Milestones.Finished | Milestones.Left;
        this.Remember(true);
        var isWhole = this.Duty is not { } done || DeepDungeonFloors.IsWhole(this.plan!.Current ?? this.entry!, done.Id);
        this.plan!.Finish(true, isWhole);
        if (this.Duty is { Kind: DutyKind.DeepDungeon } floors)
            this.entrances.DeepDungeon.Remember(floors.Id, isWhole);
        this.runsWithTeam++;
        this.lastProblem = null;
        this.Write($"{this.Duty?.Name ?? "The duty"} is done ({this.plan.Completed} so far)");
        this.EndRun();
        // What comes last is for the end, so it is known first whether another duty follows.
        this.DoChores(this.HasMore() ? ChoreTime.Between : ChoreTime.Never, () => this.Go(Stage.Preparing));
    }

    /// <summary>A member of a team doesn't know, so it always counts on it.</summary>
    private bool HasMore() => this.options.IsMember || !this.plan!.Next(this.Facts()).IsOver;

    private PlanFacts Facts() => new(DateTime.UtcNow, this.ownGearset > 0 ? Gearsets.LevelOf(this.ownGearset) : Player.Level, this.options.Bare ? int.MaxValue : Player.FreeSlots, Catalog.HasBonus)
    {
        ItemLevel = Player.ItemLevel,
        IsRested = Player.IsRested,
        HasWeeklyTomestones = Player.WeeklyTomestones is { Most: > 0 } week && week.Have >= week.Most,
        MostLevel = Player.MostLevel,
        LevelOf = Gearsets.LevelOf,
        HasJobToLevel = x => Catalog.NextJob(x, this.unfit) is not null,
        CountItem = Bags.CountWithWorn,
        HasLearned = Collection.Has,
        KnowsSpell = BlueMagic.Knows,
        IsCollected = this.ChoreBook.Glamour.HasAllOf,
    };

    private void Remember(bool success)
    {
        this.RememberPlace(success);
        if (!this.config.KeepHistory || this.Duty is not { } duty)
            return;
        try
        {
            this.history.Add(new RunRecord
            {
                At = DateTime.UtcNow,
                Seconds = (int)(DateTime.UtcNow - this.enteredAt).TotalSeconds,
                Waited = this.waited,
                Duty = duty.Id,
                Roulette = this.entry is { IsRoulette: true } roulette ? roulette.Id : 0,
                Name = duty.Name,
                Mode = this.mode,
                Job = Player.JobId,
                Level = Player.Level,
                ItemLevel = Player.ItemLevel,
                Deaths = this.deaths,
                Experience = this.before.Job == Player.JobId ? Math.Max(Player.Experience - this.before.Experience, 0) : 0,
                // With fewer than before a new week has begun, and nothing can be told.
                Tomestones = this.tomestonesBefore.Have < this.tomestonesBefore.Most && Player.WeeklyTomestones.Have - this.tomestonesBefore.Have is >= 0 and var earned ? earned : null,
                Success = success,
                Character = Svc.PlayerState.CharacterName,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "The run can't be written down");
        }
    }

    /// <summary>What the next run can use.</summary>
    private void RememberPlace(bool success)
    {
        if (this.Duty is not { } duty)
            return;
        var memory = this.learned.Memory;
        if (success)
            memory.Won(duty.Id);
        if (this.noted is { } way && (success || this.pathFailed))
            way.Notes.Finish(success && !this.pathFailed);
        foreach (var (item, count) in Bags.Counts())
        {
            if (count - this.bagsBefore.GetValueOrDefault(item) is > 0 and var more)
                memory.Found(duty.Id, item, more);
        }

        this.learned.Save();
    }

    private void EndEntering()
    {
        this.entering?.Dispose();
        this.entering = null;
        // The Scions grow with every duty.
        this.entrances.ForgetScions();
    }

    /// <param name="along">The places on the list of everything that was asked for together.</param>
    private void Skip(PlanEntry refused, string problem, IReadOnlyList<int>? along = null)
    {
        this.plan!.Skip(along ?? []);
        this.lastProblem = problem;
        this.Write($"Left out {this.catalog.Name(refused)}: {problem}", true);
    }

    /// <summary>The way in failed. That may be over in a few minutes.</summary>
    private void SetAside(PlanEntry refused, string problem)
    {
        this.lastProblem = problem;
        this.Write(this.plan!.SetAside(DateTime.UtcNow) ? $"{this.catalog.Name(refused)} is tried again later: {problem}" : $"Left out {this.catalog.Name(refused)}: {problem}", true);
    }

    /// <summary>When the gearset was chosen here, only that one is left out, and another may do.</summary>
    private void Refuse(PlanEntry refused, string problem)
    {
        var wasChosen = refused.AllJobs || refused.AsNeeded && refused.Gearset != this.ownGearset;
        if (!wasChosen || refused.Gearset == 0 || this.unfit.Contains(refused.Gearset))
        {
            this.Skip(refused, problem);
            return;
        }

        this.unfit.Add(refused.Gearset);
        this.lastProblem = problem;
        this.Write($"Left out gearset {refused.Gearset}: {problem}", true);
    }

    /// <summary>Leveling takes another dungeon when one doesn't work, and that one gets its own tries.</summary>
    private void LeaveOutWhatFails()
    {
        if (this.Duty is not { } duty)
            return;
        var times = this.failedDuties[duty.Id] = this.failedDuties.GetValueOrDefault(duty.Id) + 1;
        if (times < TriesPerDuty || this.plan!.Current?.IsOpen != true || this.forgiven >= MostForgiven)
            return;
        this.forgiven++;
        this.plan.Forgive();
        this.Write($"{duty.Name} didn't work {times} times, so it is left out for now");
    }

    private void RunFailed(string problem)
    {
        this.Remember(false);
        this.plan!.Finish(false);
        this.LeaveOutWhatFails();
        this.runsWithTeam++;
        this.lastProblem = problem;
        this.Write(problem, true);
        var isTooWeak = this.config.LearnFromDefeats && !this.options.Bare && this.Duty is { } duty && this.learned.Memory.CareIn(duty.Id).HasFlag(Care.WearBetterGear);
        this.EndRun();
        var goesOn = this.HasMore();
        this.DoChores(goesOn ? ChoreTime.Between : ChoreTime.Never, () => this.Go(Stage.Preparing));
        // Something better may have dropped in the meantime.
        if (goesOn && isTooWeak && this.chores.All(x => x is not GearChore))
            this.chores = new Queue<Chore>(this.chores.Prepend(this.ChoreBook[ChoreKind.Gear]));
    }

    private void Observe() => this.learning?.Observe(this.Look());

    /// <summary>What a recorder has to know about this moment.</summary>
    public Moment Look()
    {
        var target = Svc.Targets.Target;
        // An object is in use when the character is busy with it as the target.
        var uses = !Player.IsReady && !Player.InCombat && !Player.IsDead && target is { ObjectKind: ObjectKind.EventObj or ObjectKind.Treasure };
        return new Moment(Player.Position, Player.InCombat, this.world.InBossFight, Player.IsReady, Player.IsDead)
        {
            UsedObject = uses ? target!.BaseId : 0,
            IsCoffer = target?.ObjectKind == ObjectKind.Treasure,
        };
    }

    private void SaveLearned()
    {
        // A way without a boss isn't the way through a dungeon.
        if (this.learning is not { Bosses: > 0 } learned)
            return;
        this.learning = null;
        try
        {
            var file = this.paths.Save(learned.Finish());
            // It is only used once the player had a look at it.
            this.config.DisabledPaths.Add(file);
            this.config.Save();
            this.Write("Learned the way. Switch it on under Paths to use it.");
            Messenger.Show($"Learned the way through {this.Duty?.Name}. Switch it on under Paths to use it.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "The learned path can't be saved");
        }
    }

    private void EndRun()
    {
        this.navigation.Stop();
        this.rotation.Stop();
        this.bossMod.Stop();
        this.character.Shoot(false);
        this.character.WalkForward(false);
        this.TimesStuck += this.noted?.Runner.TimesStuck ?? 0;
        this.noted = null;
        this.eating?.Dispose();
        this.eating = null;
        this.recovery = Care.None;
        this.dangerSince = null;
        (this.driver as IDisposable)?.Dispose();
        this.driver = null;
        this.learning = null;
        // Only for the duty it was asked for.
        this.givenPath = null;
        this.firstStep = null;
        this.closedSince = null;
        this.completed = false;
        this.Drive = null;
        this.Duty = null;
    }

    private void Release()
    {
        this.EndRun();
        this.finder.Finish();
        this.entry = null;
        this.queue = null;
        this.EndEntering();
        this.EndTidying();
        this.work?.Dispose();
        this.work = null;
        this.chore = null;
        this.chores.Clear();
        this.afterwards = null;
        this.queuedAt = default;
        if (this.ownFavorites is { } favorites && favorites != this.config.Crucible.List && this.config.Crucible.Use(favorites))
            this.config.Save();
        this.ownFavorites = null;
        if (this.turnsCamera)
            this.navigation.TurnCamera(false);
        this.turnsCamera = false;
    }

    private void Go(Stage stage)
    {
        if (stage == Stage.Leaving && !this.completed)
            this.Team.Send(TeamTopic.Leave);
        this.Stage = stage;
        this.stageSince = DateTime.UtcNow;
        this.nextLeave = default;
        // These have their own chests, and nothing shows up at the end.
        var isOwnKind = this.Duty?.Kind is DutyKind.Crucible or DutyKind.Lesson or DutyKind.DeepDungeon;
        this.leftovers = stage == Stage.Finishing ? new BossLoot(TimeSpan.Zero, isOwnKind ? TimeSpan.Zero : LastCofferPatience) : null;
    }

    private void OnCompleted(IDutyStateEventArgs args)
    {
        if (this.Stage != Stage.InDuty)
            return;
        (this.driver as LessonDriver)?.End();
        if (this.driver?.MayEnd != false)
            this.completed = true;
    }

    private void OnRecommenced(IDutyStateEventArgs args) => this.driver?.Restart();

    private void Write(string text, bool isProblem = false)
    {
        this.Log.Add(DateTime.Now, text, isProblem);
        Svc.Log.Information(text);
    }
}
