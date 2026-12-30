using System.Numerics;

namespace TirelessDuty.Core;

public enum DeepDungeonChestKind
{
    Bronze = 1,
    Silver = 2,
    Gold = 3,
}

/// <summary>Which chests are worth it.</summary>
/// <param name="avoidsMimics">Leaves the kind alone that can be a mimic on this floor.</param>
public sealed class DeepDungeonChests(bool gold, bool silver, bool bronze, bool avoidsMimics)
{
    /// <summary>A silver one can explode, which costs most of the health.</summary>
    public const float HealthForSilver = 85;

    /// <summary>The weapon and the armor together, when nothing in a silver chest makes them better.</summary>
    private const int BestGear = 198;

    /// <summary>From this floor on the newer dungeons have something else in them too.</summary>
    private const int StonesFrom = 7;

    private const int Palace = 1;
    private const int Pilgrim = 4;

    /// <param name="gear">The strength of the weapon and the armor together.</param>
    /// <param name="health">In percent.</param>
    public bool Wants(DeepDungeonChestKind kind, int dungeon, int floor, int gear, float health)
    {
        if (avoidsMimics && kind == MimicOn(dungeon, floor))
            return false;
        return kind switch
        {
            DeepDungeonChestKind.Gold => gold,
            DeepDungeonChestKind.Silver => silver && health >= HealthForSilver &&
                (gear < BestGear || dungeon == Pilgrim || dungeon != Palace && floor >= StonesFrom),
            _ => bronze,
        };
    }

    /// <summary>The kind that can be a mimic. From NecroLens (MIT).</summary>
    public static DeepDungeonChestKind MimicOn(int dungeon, int floor) =>
        floor <= 30 ? DeepDungeonChestKind.Bronze :
        floor <= (dungeon == Palace ? 40 : 60) ? DeepDungeonChestKind.Silver : DeepDungeonChestKind.Gold;
}

/// <summary>Rests between fights until the health is back.</summary>
/// <param name="below">In percent. Zero never rests.</param>
public sealed class DeepDungeonRest(float below)
{
    private const float Enough = 95;

    /// <summary>When nothing comes back in this time, waiting doesn't help.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private bool rests;
    private float best;
    private DateTime betterAt;
    private float? gaveUpAt;

    /// <summary>Returns whether to stand still.</summary>
    /// <param name="health">Of whoever has the least of it, in percent.</param>
    /// <param name="recovers">False when the health doesn't come back by itself on this floor.</param>
    public bool Update(DateTime now, float health, bool inCombat, bool recovers)
    {
        if (inCombat || !recovers || health >= Enough)
        {
            this.rests = false;
            if (health >= Enough || inCombat)
                this.gaveUpAt = null;
            return false;
        }

        if (!this.rests)
        {
            // Whoever gave up only rests again when it got worse.
            if (health >= below || health >= this.gaveUpAt)
                return false;
            (this.rests, this.best, this.betterAt) = (true, health, now);
        }

        if (health > this.best)
            (this.best, this.betterAt) = (health, now);
        if (now - this.betterAt <= Patience)
            return true;
        this.gaveUpAt = health;
        this.rests = false;
        return false;
    }
}

/// <param name="IsCertain">It was seen, and isn't just a place where one can be.</param>
public readonly record struct DeepDungeonTrap(Vector3 At, bool IsCertain);

/// <summary>Which traps the way has to lead around.</summary>
public static class DeepDungeonTraps
{
    /// <summary>With a margin around what sets one off, which is 1.75 yalms.</summary>
    public const float Radius = 2.5f;

    private const float Range = 60;

    /// <summary>More than these make the search for a way slow.</summary>
    private const int Most = 40;

    /// <param name="goal">Where the way ends, or null.</param>
    /// <param name="areGone">Whether the floor has no traps anymore.</param>
    public static IReadOnlyList<DeepDungeonTrap> ToAvoid(IEnumerable<DeepDungeonTrap> known, Vector3 here, Vector3? goal, bool areGone)
    {
        if (areGone)
            return [];
        // From inside of such a place, or into it, there would be no way at all.
        return
        [
            .. known.Where(x => Flat(x.At, here) is > Radius and <= Range && (goal is not { } end || Flat(x.At, end) > Radius))
                .OrderByDescending(x => x.IsCertain).ThenBy(x => Flat(x.At, here)).Take(Most),
        ];
    }

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
}
