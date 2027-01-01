using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Driving;

/// <summary>Plays one duty in one way.</summary>
internal interface IDriver
{
    string Status { get; }

    /// <summary>Why it can't go on, or null.</summary>
    string? Problem { get; }

    void Update();

    /// <summary>The party starts over after a defeat.</summary>
    void Restart()
    {
    }

    /// <summary>Whether the duty can be over at all when the game says so. Not halfway through the floors of a deep dungeon.</summary>
    bool MayEnd => true;

    /// <summary>The way out was used, so the duty is done as soon as the player is outside.</summary>
    bool IsLeaving => false;

    /// <summary>What it means that the player is outside before the duty was done, or null.</summary>
    string? LeftProblem => null;
}

/// <summary>Leads along a path.</summary>
/// <param name="waits">Whether it looks after others who come along.</param>
/// <param name="withStrangers">Whether these are players who heal and need mana.</param>
/// <param name="pullsMore">Whether it may pull more as long as the healer copes.</param>
/// <param name="wallToWall">Whether it leaves fights with NPCs behind, because the player wants to pull everything at once.</param>
internal sealed class PathDriver(PathRunner runner, DutyPath path, World world, Character character, bool waits, bool withStrangers, bool pullsMore, bool wallToWall) : IDriver
{
    private static readonly TimeSpan EndLimit = TimeSpan.FromMinutes(3);

    private readonly PartyPacer pacer = new();
    private readonly Escort escort = new();
    private readonly PartyRest rest = new();
    private readonly PullSize pull = new();
    private DateTime? endedAt;

    /// <summary>The next places to walk to.</summary>
    public IEnumerable<(int Index, PathStep Step)> Ahead(int count) =>
        path.Steps.Index().Skip(runner.Index).Where(x => x.Item.At is not null).Take(count).Select(x => (x.Index, x.Item));

    public string Status { get; private set; } = "";

    public string? Problem => runner.Problem ??
        (DateTime.UtcNow - this.endedAt > EndLimit ? "The path is over, but the duty isn't done." : null);

    public void Update()
    {
        character.KeepShooting();
        var party = waits ? Player.Companions() : [];
        var npcs = waits && !withStrangers ? Player.Npcs() : [];
        var order = new EscortOrder(EscortAct.GoOn);
        if (npcs.Count > 0 && wallToWall)
            party.AddRange(npcs);
        else if (npcs.Count > 0)
            order = this.escort.Decide(DateTime.UtcNow, new EscortFacts(Player.Position, Player.InCombat, world.InBossFight, runner.IgnoresFights, world.Health), npcs);
        if (Player.IsReady && !Player.IsDead && this.Joins(order))
            return;

        var resting = withStrangers ? this.rest.FindReason(DateTime.UtcNow, Player.InCombat, world.Health, party) : null;
        if (withStrangers && pullsMore)
        {
            this.pull.Observe(Player.InCombat, world.InBossFight, world.Health, party);
            runner.PullsUntil = this.pull.MostEnemies;
        }

        var mayWalk = resting is null && order.Act == EscortAct.GoOn && (!waits || this.pacer.MayWalk(DateTime.UtcNow, Player.Position, party));
        var state = runner.Update(DateTime.UtcNow, world, character, mayWalk);
        this.endedAt = state != RunnerState.Done || Player.InCombat ? null : this.endedAt ?? DateTime.UtcNow;
        this.Status = state == RunnerState.Done ? "At the end of the path" :
            resting ?? (!mayWalk && !Player.InCombat ? "Waiting for the party" :
            runner.WaitsForMap && !Player.InCombat ? "Waiting until Tireless Navigation knows the jumps here" :
            $"Step {runner.Progress.Number} of {runner.Progress.Count}: {(character.IsOpening ? "Opening a coffer" : Describe(runner.Step))}");
    }

    /// <summary>Goes to a fight of the NPCs. Returns true while it does.</summary>
    private bool Joins(EscortOrder order)
    {
        var joins = order.Act switch
        {
            EscortAct.Return => character.WalkTo(order.At, 5) != WalkState.Failed,
            EscortAct.Help => character.Help(order.At),
            _ => false,
        };
        if (joins)
            this.Status = order.Act == EscortAct.Return ? "Going back to the party, which is fighting" : "Helping the party in a fight";
        return joins;
    }

    public void Skip() => runner.Skip(character);

    public void Loads() => runner.Loads(DateTime.UtcNow);

    private static string Describe(PathStep? step) => step switch
    {
        null => "",
        { Note.Length: > 0 } => step.Note,
        _ => step.Kind switch
        {
            StepKind.Move => "Walking",
            StepKind.Boss => "Boss",
            StepKind.Interact => "Using an object",
            StepKind.Treasure => "Opening a coffer",
            StepKind.Wait or StepKind.WaitFor => "Waiting",
            StepKind.KillInRange => "Clearing the way",
            _ => step.Kind.ToString(),
        },
    };
}

/// <summary>Stays with a party that knows the way.</summary>
internal sealed class FollowDriver(Navigation navigation, BossMod bossMod, World world, Character character, Configuration config, bool loots) : IDriver
{
    private const float Leash = 25;

    /// <summary>Heals reach farther, but the tank keeps moving.</summary>
    private const float HealerLeash = 15;
    private const float Vanished = 50;
    private const float BossLootReach = 40;

    private readonly BossLoot loot = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));

    private ulong leader;
    private Vector3? lastSeen;
    private Vector3? lostAt;
    private DateTime lostUntil;

    public string Status { get; private set; } = "";

    public string? Problem => null;

    public void Update()
    {
        this.loot.Observe(loots && Player.InCombat && world.InBossFight);
        if (!Player.IsReady)
            return;

        if (Following.Choose(Player.Companions(), this.leader) is not { } companion)
        {
            navigation.Stop();
            this.Status = "Waiting for the party";
            return;
        }

        if (companion.Id != this.leader)
            (this.leader, this.lastSeen, this.lostAt) = (companion.Id, null, null);

        // Whoever leads went through a door that has to be used.
        if (this.lastSeen is { } before && Vector3.Distance(before, companion.Position) > Vanished && Vector3.Distance(before, Player.Position) < Vanished * 2)
            (this.lostAt, this.lostUntil) = (before, DateTime.UtcNow.AddSeconds(40));
        this.lastSeen = companion.Position;

        var distance = Vector3.Distance(companion.Position, Player.Position);
        if (Player.InCombat && bossMod.IsAvailable && distance < (Player.Role == JobRole.Healer ? HealerLeash : Leash))
        {
            navigation.Stop();
            this.Status = "Fighting";
            return;
        }

        if (this.lostAt is { } door && this.UseDoor(door, distance))
            return;

        // While none has shown up it stays with the party, which often stands at the coffer already.
        var opens = false;
        if (this.loot.IsDue && !Player.InCombat && distance < Vanished)
            this.loot.Update(DateTime.UtcNow, true, () => opens = character.OpenCoffer(BossLootReach));
        if (opens || loots && !Player.InCombat && distance < Leash && !config.OnlyBossLoot && character.OpenCoffer(10, true))
        {
            this.Status = "Opening a coffer";
            return;
        }

        this.Status = companion.Role == JobRole.Tank ? "Following the tank" : "Following the party";
        if (Svc.Objects.Any(x => x.GameObjectId == companion.Id))
            navigation.Follow(companion.Id, 2, 5);
        else
            navigation.WalkTo(companion.Position, 5);
    }

    public void Restart() => (this.lastSeen, this.lostAt) = (null, null);

    private bool UseDoor(Vector3 door, float distance)
    {
        if (distance < Vanished || DateTime.UtcNow > this.lostUntil)
        {
            this.lostAt = null;
            return false;
        }

        this.Status = "Going after the party";
        // The question of the door, and not of someone else.
        if (Vector3.Distance(door, Player.Position) < 8 && GameUi.Answer(true) || navigation.WalkTo(door, 3) == WalkState.Walking)
            return true;
        var closest = World.Closest(Svc.Objects.Where(x => x.ObjectKind == ObjectKind.EventObj && x.IsTargetable && Vector3.Distance(x.Position, door) < 12));
        if (closest is not null)
            character.Interact([closest.BaseId]);
        return closest is not null;
    }
}

/// <summary>Fights in one room.</summary>
internal sealed class ArenaDriver(Navigation navigation, Character character, TimeSpan delay) : IDriver
{
    private const float Arena = 100;
    private const float Together = 30;

    private static readonly TimeSpan Longer = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan EmptyLimit = TimeSpan.FromMinutes(3);

    private DateTime since = DateTime.UtcNow;
    private DateTime? emptySince;

    public string Status { get; private set; } = "";

    public string? Problem => DateTime.UtcNow - this.emptySince > EmptyLimit ? "There is nothing to fight here." : null;

    public void Update()
    {
        if (!Player.IsReady)
            return;

        if (Player.InCombat)
        {
            navigation.Stop();
            this.since = DateTime.UtcNow;
            this.emptySince = null;
            this.Status = "Fighting";
            return;
        }

        var waited = DateTime.UtcNow - this.since;
        var companions = Player.Companions();
        var apart = companions.Any(x => !x.IsAlive || Vector3.Distance(x.Position, Player.Position) > Together);
        if (waited < delay || apart && waited < delay + Longer)
        {
            this.Status = companions.Count > 0 ? "Giving the party time to get ready" : "Getting ready";
            return;
        }

        var engages = character.Engage(Arena);
        this.emptySince = engages ? null : this.emptySince ?? DateTime.UtcNow;
        this.Status = engages ? "Starting the fight" : "There is nothing to fight here. If this goes on, walk on yourself";
    }

    public void Restart() => (this.since, this.emptySince) = (DateTime.UtcNow, null);
}

/// <summary>Only fights, and leaves the way to the player.</summary>
internal sealed class HandsOffDriver(string reason) : IDriver
{
    public string Status => reason;

    public string? Problem => null;

    public void Update()
    {
    }
}
