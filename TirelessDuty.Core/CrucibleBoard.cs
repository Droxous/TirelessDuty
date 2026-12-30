using System.Numerics;

namespace TirelessDuty.Core;

/// <summary>What waits on a square, with the numbers of the game.</summary>
public enum CrucibleStopKind
{
    Unknown,
    Start,
    Enemy,
    Elite,
    Boss,
    Shop,
    Camp,
    Treasure,
    Random,
}

/// <summary>Which way to take across a board.</summary>
public enum CrucibleWay
{
    /// <summary>What the path file says. Without one it is the safe way.</summary>
    Path,

    /// <summary>Few fights, many camps.</summary>
    Safe,

    /// <summary>Many fights, which give points and loot.</summary>
    Points,
}

/// <param name="At">On the ground, as X and Z.</param>
public sealed record CrucibleStop(int Id, CrucibleStopKind Kind, Vector2 At)
{
    public bool IsFight => this.Kind is CrucibleStopKind.Enemy or CrucibleStopKind.Elite or CrucibleStopKind.Boss;
}

/// <summary>The squares of a board and the ways between them.</summary>
public sealed class CrucibleBoard
{
    /// <summary>Someone who is farther from every square is in an arena.</summary>
    private const float Reach = 12;

    private readonly Dictionary<int, CrucibleStop> stops;
    private readonly ILookup<int, int> ways;

    public CrucibleBoard(IEnumerable<CrucibleStop> stops, IEnumerable<(int From, int To)> ways)
    {
        this.stops = stops.ToDictionary(x => x.Id);
        this.ways = ways.Where(x => x.From != x.To && this.stops.ContainsKey(x.From) && this.stops.ContainsKey(x.To)).Distinct().ToLookup(x => x.From, x => x.To);
    }

    /// <summary>Whether there is a way from a start to a boss, so that the board can be trusted.</summary>
    public bool IsComplete => this.stops.Values.Any(x => x.Kind == CrucibleStopKind.Start && this.Reaches(x, y => y.Kind == CrucibleStopKind.Boss, _ => true, []));

    public IReadOnlyCollection<CrucibleStop> Stops => this.stops.Values;

    public IEnumerable<CrucibleStop> Next(CrucibleStop stop) => this.ways[stop.Id].Select(x => this.stops[x]);

    /// <summary>The square closest to someone, or null in an arena.</summary>
    public CrucibleStop? StopAt(Vector2 position) =>
        this.stops.Values.MinBy(x => Vector2.Distance(x.At, position)) is { } closest && Vector2.Distance(closest.At, position) <= Reach ? closest : null;

    /// <summary>Whether a camp can be reached from here without a fight.</summary>
    public bool HasCampAhead(CrucibleStop stop) =>
        this.Reaches(stop, x => x.Kind == CrucibleStopKind.Camp, x => !x.IsFight && x.Kind != CrucibleStopKind.Random, []);

    /// <summary>Where to go from here, or null at the end.</summary>
    public CrucibleStop? Choose(CrucibleStop from, CrucibleWay way)
    {
        var known = new Dictionary<int, int>();
        return this.Next(from).OrderByDescending(x => this.Worth(x, way, known)).ThenBy(x => x.Id).FirstOrDefault();
    }

    /// <summary>
    /// Where a place of the board's grid is in the world, judged by the closest places that are known. Null with less than two of them.
    /// </summary>
    public static float? Estimate(IEnumerable<(int Grid, float World)> known, int grid)
    {
        var closest = known.GroupBy(x => x.Grid).Select(x => x.First()).OrderBy(x => Math.Abs(x.Grid - grid)).Take(2).ToList();
        if (closest.Count > 0 && closest[0].Grid == grid)
            return closest[0].World;
        return closest.Count < 2
            ? null
            : closest[0].World + ((grid - closest[0].Grid) * (closest[1].World - closest[0].World) / (closest[1].Grid - closest[0].Grid));
    }

    /// <summary>What everything from this square to the boss is worth.</summary>
    private int Worth(CrucibleStop stop, CrucibleWay way, Dictionary<int, int> known)
    {
        if (known.TryGetValue(stop.Id, out var worth))
            return worth;
        // For a way that would lead in a circle.
        known[stop.Id] = 0;
        var next = this.Next(stop).ToList();
        return known[stop.Id] = Worth(stop.Kind, way) + (next.Count > 0 ? next.Max(x => this.Worth(x, way, known)) : 0);
    }

    private static int Worth(CrucibleStopKind kind, CrucibleWay way) => (kind, way) switch
    {
        (CrucibleStopKind.Elite, CrucibleWay.Points) => 6,
        (CrucibleStopKind.Enemy, CrucibleWay.Points) => 4,
        (CrucibleStopKind.Random, CrucibleWay.Points) => 3,
        (CrucibleStopKind.Treasure, CrucibleWay.Points) => 3,
        (CrucibleStopKind.Shop, CrucibleWay.Points) => 2,
        (CrucibleStopKind.Camp, CrucibleWay.Points) => 1,
        (CrucibleStopKind.Elite, _) => -8,
        (CrucibleStopKind.Enemy, _) => -4,
        (CrucibleStopKind.Random, _) => -2,
        (CrucibleStopKind.Camp, _) => 3,
        (CrucibleStopKind.Treasure, _) => 2,
        (CrucibleStopKind.Shop, _) => 1,
        _ => 0,
    };

    private bool Reaches(CrucibleStop from, Func<CrucibleStop, bool> isGoal, Func<CrucibleStop, bool> mayPass, HashSet<int> seen)
    {
        foreach (var next in this.Next(from))
        {
            if (isGoal(next) || mayPass(next) && seen.Add(next.Id) && this.Reaches(next, isGoal, mayPass, seen))
                return true;
        }

        return false;
    }
}

/// <summary>
/// Leads from square to square. A square starts what it has by itself once someone stands on it: a window, or a fight in an arena
/// elsewhere, from where the player comes back to the same square.
/// </summary>
public sealed class CrucibleWalk(CrucibleBoard board, CrucibleWay way)
{
    /// <summary>How close to its middle someone stands on a square.</summary>
    private const float On = 1.5f;

    /// <summary>Squares are eight or nine yalms apart.</summary>
    private const float Beside = 4;

    /// <summary>For squares where something came up already.</summary>
    private static readonly TimeSpan Afterwards = TimeSpan.FromSeconds(2);

    /// <summary>For squares where something still has to come up.</summary>
    private static readonly TimeSpan Before = TimeSpan.FromSeconds(6);

    /// <summary>A fight takes longer to start. Someone who joins in the middle may have won it already.</summary>
    private static readonly TimeSpan BeforeFight = TimeSpan.FromSeconds(25);

    private DateTime? since;
    private bool happened;

    /// <summary>The square to walk to, or null at the end of the board.</summary>
    public CrucibleStop? Goal { get; private set; }

    public bool IsAtEnd { get; private set; }

    /// <summary>To be called on every frame on the board.</summary>
    /// <param name="isBusy">Whether a window or anything else holds the player here.</param>
    public void OnBoard(DateTime now, Vector2 position, bool isBusy)
    {
        if (this.IsAtEnd || board.StopAt(position) is not { } here)
            return;

        this.Goal ??= here;
        var distance = Vector2.Distance(position, this.Goal.At);
        // Whatever happened, it was on another square.
        this.happened &= distance <= Beside;
        if (isBusy)
        {
            // The window in front of a fight is only its beginning.
            this.happened |= distance <= Beside && this.Goal.Kind is (CrucibleStopKind.Shop or CrucibleStopKind.Camp or CrucibleStopKind.Treasure);
            this.since = null;
            return;
        }

        // After a fight the player may stand next to the middle.
        if (!this.happened && this.Goal.Kind != CrucibleStopKind.Start && distance > On)
        {
            this.since = null;
            return;
        }

        this.since ??= now;
        var wait = this.happened || this.Goal.Kind == CrucibleStopKind.Start ? Afterwards : this.Goal.IsFight ? BeforeFight : Before;
        if (now - this.since < wait)
            return;

        this.Goal = board.Choose(this.Goal, way);
        this.IsAtEnd = this.Goal is null;
        this.since = null;
        this.happened = false;
    }

    /// <summary>To be called on every frame in an arena.</summary>
    public void InArena() => (this.happened, this.since) = (true, null);
}

/// <summary>Keeps a path in step with the board, because the game moves the player between the board and the arenas.</summary>
public static class CruciblePaths
{
    /// <summary>
    /// The step to go on with after the player was moved, or null when the path is in step already.
    /// </summary>
    /// <param name="index">The step the path is at.</param>
    /// <param name="intoArena">False for the way back.</param>
    public static int? After(DutyPath path, int index, bool intoArena)
    {
        var steps = path.Steps;
        if (index < 0 || index >= steps.Count)
            return null;
        if (!intoArena)
            return steps[index].Kind == StepKind.Boss ? index + 1 : null;
        if (steps[index].Kind == StepKind.Boss)
            return null;
        for (var i = index; i < steps.Count; i++)
        {
            if (steps[i].Kind == StepKind.Boss)
                return i;
        }

        return null;
    }
}
