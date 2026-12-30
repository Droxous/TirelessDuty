namespace TirelessDuty.Core;

/// <summary>Who comes along to a board.</summary>
public enum CrucibleTeamChoice
{
    /// <summary>The highest ranks.</summary>
    Strongest,

    /// <summary>The lowest ranks, so that all of them grow.</summary>
    Leveling,

    /// <summary>The ones the player picked.</summary>
    Own,
}

/// <summary>How many come along to grow. A smaller team shares the experience among fewer.</summary>
public enum CrucibleLeveling
{
    WholeTeam,
    ThreeFewer,
    OnlyThree,

    /// <summary>The three strongest do the fighting, and the lowest fill up. Two places stay empty.</summary>
    WithStrongest,
}

public enum CrucibleDegree
{
    Standard,
    First,
    Second,
    Third,
}

/// <summary>A familiar in the bestiary.</summary>
/// <param name="Family">What kind of beast it is, as the game counts them.</param>
/// <param name="Rank">Zero as long as nobody looked.</param>
/// <param name="Experience">Towards the next rank.</param>
public sealed record Familiar(uint Number, int Family, int Rank, long Experience);

public sealed record CrucibleTeamOptions
{
    public CrucibleTeamChoice Choice { get; init; }

    public CrucibleLeveling Leveling { get; init; }

    /// <summary>For the strongest: how many at most.</summary>
    public int Most { get; init; } = CrucibleTeams.Largest;

    /// <summary>Only familiars of this family, or zero for all.</summary>
    public int Family { get; init; }

    /// <summary>Who comes first among equals, in this order.</summary>
    public IReadOnlyList<uint> Favorites { get; init; } = [];

    public IReadOnlyCollection<uint> Avoided { get; init; } = [];

    public IReadOnlyList<uint> Own { get; init; } = [];
}

/// <summary>Puts a team together before a board.</summary>
public static class CrucibleTeams
{
    public const int Fighters = 3;
    public const int Largest = 15;

    /// <summary>How many the options ask for.</summary>
    /// <param name="places">How many the board allows.</param>
    public static int Size(CrucibleTeamOptions options, int places)
    {
        places = Math.Clamp(places, Fighters, Largest);
        return options.Choice switch
        {
            CrucibleTeamChoice.Strongest => Math.Clamp(options.Most, Fighters, places),
            CrucibleTeamChoice.Leveling => Math.Max(Fighters, options.Leveling switch
            {
                CrucibleLeveling.ThreeFewer => places - 3,
                CrucibleLeveling.OnlyThree => Fighters,
                CrucibleLeveling.WithStrongest => places - 2,
                _ => places,
            }),
            _ => places,
        };
    }

    /// <summary>The numbers of everyone who comes along.</summary>
    public static IReadOnlyList<uint> Choose(IEnumerable<Familiar> owned, CrucibleTeamOptions options, int places)
    {
        var size = Size(options, places);
        var able = owned.Where(x => options.Family == 0 || x.Family == options.Family).ToList();
        if (options.Choice == CrucibleTeamChoice.Own)
            return [.. options.Own.Distinct().Where(x => able.Any(y => y.Number == x)).Take(size)];

        able.RemoveAll(x => options.Avoided.Contains(x.Number));
        var strongest = able.OrderByDescending(x => x.Rank).ThenBy(x => PlaceIn(options.Favorites, x.Number)).ThenBy(x => x.Number);
        if (options.Choice == CrucibleTeamChoice.Strongest)
            return [.. strongest.Take(size).Select(x => x.Number)];

        var lowest = able.OrderBy(x => x.Rank).ThenBy(x => x.Experience).ThenBy(x => x.Number);
        var first = options.Leveling == CrucibleLeveling.WithStrongest ? strongest.Take(Fighters) : [];
        return [.. first.Concat(lowest).Select(x => x.Number).Distinct().Take(size)];
    }

    public static int PlaceIn(IReadOnlyList<uint> list, uint number)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == number)
                return i;
        }

        return int.MaxValue;
    }
}

/// <summary>A familiar in the window of the team.</summary>
/// <param name="Row">The place in the window.</param>
/// <param name="MostHealth">Zero before a board.</param>
/// <param name="Slot">The place among those who are picked for a fight, or null.</param>
/// <param name="Food">What it ate on this board.</param>
public sealed record TeamMember(int Row, uint Number, int Rank, uint Health, uint MostHealth, int? Slot, bool IsDisabled, int Meals, int MostMeals, IReadOnlyList<uint> Food)
{
    public bool IsAlive => this.MostHealth == 0 || this.Health > 0;

    /// <summary>From 0 to 100.</summary>
    public float Percent => this.MostHealth == 0 ? 100 : this.Health * 100f / this.MostHealth;
}

/// <summary>Decides about the team while it is on a board.</summary>
/// <param name="favorites">Who comes first among equals, in this order.</param>
/// <param name="spared">Who only fights when there aren't enough others.</param>
public sealed class CrucibleLineup(IReadOnlyList<uint> favorites, IReadOnlyCollection<uint> spared)
{
    /// <summary>How many can rest at a camp.</summary>
    private const int Beds = 2;

    /// <summary>In percent. Whoever is hurt this badly wouldn't last long.</summary>
    private const float BadlyHurt = 25;

    /// <summary>Who fights next, the first one first.</summary>
    public IReadOnlyList<TeamMember> Fighters(IEnumerable<TeamMember> team) => [.. this.Order(team.Where(x => x.IsAlive)).Take(CrucibleTeams.Fighters)];

    /// <summary>
    /// The row to click so that the picked ones become the wanted ones, or null when they are. Whoever is wrong goes first, because
    /// the others move up.
    /// </summary>
    public static int? NextClick(IReadOnlyList<TeamMember> team, IReadOnlyList<TeamMember> wanted)
    {
        var picked = team.Where(x => x.Slot is not null).OrderBy(x => x.Slot).ToList();
        for (var i = picked.Count - 1; i >= 0; i--)
        {
            if (i >= wanted.Count || picked[i].Number != wanted[i].Number)
                return picked[i].Row;
        }

        return picked.Count < wanted.Count ? wanted[picked.Count].Row : null;
    }

    /// <summary>Who sleeps at a camp. With nobody the player rests alone, which heals the player more.</summary>
    /// <param name="below">In percent.</param>
    public static IReadOnlyList<TeamMember> Sleepers(IEnumerable<TeamMember> team, float below) =>
        [.. team.Where(x => x.IsAlive && x.MostHealth > 0 && x.Percent < below).OrderBy(x => x.Percent).Take(Beds)];

    /// <summary>Who may eat this, the best first.</summary>
    public IReadOnlyList<TeamMember> Eaters(IEnumerable<TeamMember> team, uint food) =>
        [.. this.Order(team.Where(x => x.IsAlive && !x.IsDisabled && x.Meals < x.MostMeals && !x.Food.Contains(food)))];

    private IEnumerable<TeamMember> Order(IEnumerable<TeamMember> team) => team
        .OrderBy(x => spared.Contains(x.Number))
        .ThenBy(x => x.Percent < BadlyHurt)
        .ThenByDescending(x => x.Rank)
        .ThenBy(x => CrucibleTeams.PlaceIn(favorites, x.Number))
        .ThenBy(x => x.Row);
}
