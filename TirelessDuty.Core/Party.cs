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

public sealed record Companion(ulong Id, JobRole Role, Vector3 Position, bool IsAlive);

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
    private bool gaveUp;

    public bool MayWalk(DateTime now, Vector3 position, IEnumerable<Companion> party)
    {
        var farthest = party.Where(x => x.IsAlive).Select(x => Vector3.Distance(x.Position, position)).DefaultIfEmpty(0).Max();
        if (farthest <= closeEnough || this.waitingSince is null && farthest <= tooFar)
        {
            this.waitingSince = null;
            this.gaveUp = false;
            return true;
        }

        if (this.gaveUp)
            return true;
        this.waitingSince ??= now;
        this.gaveUp = now - this.waitingSince >= TimeSpan.FromSeconds(patience);
        if (this.gaveUp)
            this.waitingSince = null;
        return this.gaveUp;
    }
}
