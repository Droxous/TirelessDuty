using System.Numerics;

namespace TirelessDuty.Core;

public enum DriveMode
{
    /// <summary>Walks a path and leads.</summary>
    Path,

    /// <summary>Stays with the party, which knows the way.</summary>
    Follow,

    /// <summary>One room with a boss.</summary>
    Arena,

    /// <summary>Leaves the walking to the player.</summary>
    HandsOff,
}

public sealed record DriveFacts(DutyKind Kind, JobRole Role, EntryMode Mode, bool HasPath, bool HasCompany, bool LeadsAsTank);

public static class DriveRules
{
    public static DriveMode Choose(DriveFacts facts)
    {
        if (facts.Mode != EntryMode.Matched)
            return facts.HasPath ? DriveMode.Path : facts.Kind is DutyKind.Trial or DutyKind.Raid or DutyKind.Lesson ? DriveMode.Arena : DriveMode.HandsOff;

        // Strangers set the pace, unless they wait for the tank.
        return facts.Kind switch
        {
            DutyKind.AllianceRaid => facts.HasCompany ? DriveMode.Follow : DriveMode.HandsOff,
            _ when facts.Role != JobRole.Tank && facts.HasCompany => DriveMode.Follow,
            DutyKind.Trial or DutyKind.Raid => DriveMode.Arena,
            _ => facts is { HasPath: true, LeadsAsTank: true } ? DriveMode.Path : DriveMode.HandsOff,
        };
    }
}

public sealed record Companion(ulong Id, JobRole Role, Vector3 Position, bool IsAlive)
{
    /// <summary>From 0 to 1.</summary>
    public float Health { get; init; } = 1;

    /// <summary>From 0 to 1.</summary>
    public float Mana { get; init; } = 1;

    /// <summary>In a fight, whether the character is in it or not. Only known of the game's NPCs.</summary>
    public bool IsFighting { get; init; }
}

public static class Following
{
    /// <summary>Who knows the way best: the tank, then a healer, then whoever is closest to the others.</summary>
    public static Companion? Choose(IReadOnlyList<Companion> party, ulong current)
    {
        var alive = party.Where(x => x.IsAlive).ToList();
        if (alive.Count == 0)
            return null;

        var best = alive.Min(x => Rank(x.Role));
        var candidates = alive.Where(x => Rank(x.Role) == best).ToList();
        // Doesn't switch between two tanks all the time.
        return candidates.FirstOrDefault(x => x.Id == current) ??
               candidates.MinBy(x => alive.Sum(y => Vector3.Distance(x.Position, y.Position)));
    }

    private static int Rank(JobRole role) => role switch
    {
        JobRole.Tank => 0,
        JobRole.Healer => 1,
        _ => 2,
    };
}

/// <summary>Whoever leads waits for the ones behind, but not forever.</summary>
public sealed class PartyPacer(float tooFar = 30, float closeEnough = 15, double patience = 15)
{
    private DateTime? waitingSince;

    /// <summary>How far the farthest one was when it stopped waiting, or null.</summary>
    private float? gaveUpAt;

    public bool MayWalk(DateTime now, Vector3 position, IEnumerable<Companion> party)
    {
        var farthest = party.Where(x => x.IsAlive).Select(x => Vector3.Distance(x.Position, position)).DefaultIfEmpty(0).Max();
        if (farthest <= closeEnough || this.waitingSince is null && farthest <= tooFar)
        {
            this.waitingSince = null;
            this.gaveUpAt = null;
            return true;
        }

        // It doesn't leave them behind for good, but waits again a little farther on.
        if (this.gaveUpAt is { } last && farthest <= last + tooFar)
            return true;
        this.gaveUpAt = null;
        this.waitingSince ??= now;
        if (now - this.waitingSince < TimeSpan.FromSeconds(patience))
            return false;
        this.waitingSince = null;
        this.gaveUpAt = farthest;
        return true;
    }
}

/// <summary>A tank who leads strangers waits until everyone can go on, but not forever.</summary>
public sealed class PartyRest
{
    private const float EnoughMana = 0.35f;
    private const float EnoughHealth = 0.7f;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>To raise someone takes longer.</summary>
    private static readonly TimeSpan PatienceForTheDead = TimeSpan.FromSeconds(45);

    private DateTime? since;

    /// <summary>What it waits for, or null when it goes on.</summary>
    /// <param name="health">Of the tank.</param>
    public string? FindReason(DateTime now, bool inCombat, float health, IReadOnlyList<Companion> party)
    {
        var isDead = party.Any(x => !x.IsAlive);
        var reason = inCombat ? null :
            isDead ? "Waiting until everyone is alive" :
            party.Any(x => x.Role == JobRole.Healer && x.Mana < EnoughMana) ? "Waiting for the healer's mana" :
            health < EnoughHealth && party.Any(x => x.Role == JobRole.Healer) ? "Waiting for a heal" : null;
        if (reason is null)
        {
            this.since = null;
            return null;
        }

        this.since ??= now;
        return now - this.since < (isDead ? PatienceForTheDead : Patience) ? reason : null;
    }
}

/// <summary>Pulls more enemies at once while the healer copes with it, and fewer after it went badly.</summary>
public sealed class PullSize
{
    /// <summary>How many enemies may already be on the tank while it goes on to the next ones. The first step is one group at a time.</summary>
    private static readonly int[] Steps = [0, 4, 8];

    private const float Safe = 0.5f;
    private const float Tight = 0.25f;
    private const float EnoughMana = 0.5f;

    private int step;
    private bool fought;
    private bool sawBoss;
    private float lowest = 1;
    private float mana = 1;
    private bool died;

    /// <summary>With as many or fewer enemies the tank goes on. Zero stops for every fight.</summary>
    public int MostEnemies => Steps[this.step];

    /// <summary>To be called all the time.</summary>
    public void Observe(bool inCombat, bool isBoss, float health, IReadOnlyList<Companion> party)
    {
        if (inCombat)
        {
            // A boss says nothing about groups of enemies.
            this.sawBoss |= isBoss;
            this.fought = !this.sawBoss;
            this.lowest = Math.Min(this.lowest, health);
            this.mana = Math.Min(this.mana, party.Where(x => x.Role == JobRole.Healer).Select(x => x.Mana).DefaultIfEmpty(0).Min());
            this.died |= health <= 0 || party.Any(x => !x.IsAlive);
            return;
        }

        if (this.fought)
        {
            // The fight may be over in the same moment.
            if (this.died || health <= 0)
                this.step = 0;
            else if (this.lowest < Tight)
                this.step = Math.Max(this.step - 1, 0);
            else if (this.lowest >= Safe && this.mana >= EnoughMana)
                this.step = Math.Min(this.step + 1, Steps.Length - 1);
        }

        (this.fought, this.sawBoss, this.lowest, this.mana, this.died) = (false, false, 1, 1, false);
    }
}
