namespace TirelessDuty.Core;

public enum DeepDungeonGoalKind
{
    /// <summary>The way down.</summary>
    Passage,

    /// <summary>Where somebody of the party is raised.</summary>
    Return,

    /// <summary>A room nobody has seen yet.</summary>
    Explore,

    /// <summary>A room that was empty, where enemies may have come back.</summary>
    Search,
}

/// <param name="Way">The rooms to go through, up to the goal. Empty when the character is there already.</param>
public sealed record DeepDungeonGoal(DeepDungeonGoalKind Kind, IReadOnlyList<int> Way);

/// <summary>What matters for the next step on a floor.</summary>
public sealed record DeepDungeonMoment(DeepDungeonMap Map, int Room)
{
    public bool IsPassageOpen { get; init; }

    public bool IsReturnOpen { get; init; }

    /// <summary>Somebody of the party, but not the player.</summary>
    public bool SomebodyIsDead { get; init; }
}

/// <param name="Room">Where it stands, or -1.</param>
/// <param name="IsAvoided">Better left alone, such as a mimic.</param>
public sealed record DeepDungeonEnemy(ulong Id, int Room, float Distance, bool IsAvoided);

/// <summary>Finds the way across one floor.</summary>
/// <param name="clears">Sees every room and fights everyone, instead of leaving as soon as the passage is open.</param>
public sealed class DeepDungeonWalk(bool clears)
{
    private readonly Dictionary<int, int> visits = [];
    private readonly HashSet<int> blocked = [];
    private int clock;

    /// <summary>To be called with the room the character is in, as often as one likes.</summary>
    public void Visit(int room)
    {
        if (room is < 0 or >= DeepDungeonMap.Size)
            return;
        this.visits[room] = ++this.clock;
        this.blocked.Remove(room);
    }

    /// <summary>There is no way into this room, so another one has to do.</summary>
    public void Block(int room) => this.blocked.Add(room);

    /// <summary>Tries everything again. Returns false when nothing was left out.</summary>
    public bool Unblock()
    {
        var had = this.blocked.Count > 0;
        this.blocked.Clear();
        return had;
    }

    /// <summary>Where to go when nothing in the room is of interest. Null when there is nowhere to go.</summary>
    public DeepDungeonGoal? Choose(DeepDungeonMoment moment)
    {
        if (moment.SomebodyIsDead)
        {
            // Nobody goes down before everyone is up again. The enemies open the way back too.
            return moment.IsReturnOpen && this.Go(moment, DeepDungeonGoalKind.Return, x => moment.Map.Has(x, DeepDungeonRoom.Return)) is { } back ? back : this.LookAround(moment);
        }

        var unseen = this.Go(moment, DeepDungeonGoalKind.Explore, this.IsUnseen);
        if (!moment.IsPassageOpen || clears && unseen is not null)
            return unseen ?? this.LookAround(moment);
        return this.Go(moment, DeepDungeonGoalKind.Passage, x => moment.Map.Has(x, DeepDungeonRoom.Passage)) ?? this.LookAround(moment);
    }

    /// <summary>The passage is open and known, but rooms on the way there couldn't be entered.</summary>
    public bool IsCutOff(DeepDungeonMoment moment)
    {
        bool IsPassage(int room) => moment.Map.Has(room, DeepDungeonRoom.Passage);
        return moment is { IsPassageOpen: true, SomebodyIsDead: false } && this.blocked.Count > 0 && !IsPassage(moment.Room) &&
               moment.Map.WayTo(moment.Room, IsPassage, this.blocked).Count == 0 && moment.Map.WayTo(moment.Room, IsPassage, new HashSet<int>()).Count > 0;
    }

    /// <summary>Whether enemies are still needed.</summary>
    public bool Hunts(DeepDungeonMoment moment) => clears || (moment.SomebodyIsDead ? !moment.IsReturnOpen : !moment.IsPassageOpen);

    /// <summary>The next enemy to fight: in this room, or in one right next to it. Null when there is none.</summary>
    public DeepDungeonEnemy? ChooseEnemy(DeepDungeonMoment moment, IEnumerable<DeepDungeonEnemy> enemies)
    {
        if (!this.Hunts(moment))
            return null;
        // Behind a wall somebody can be close, and the way there still be long.
        var near = moment.Map.Next(moment.Room).Where(x => !this.blocked.Contains(x)).Append(moment.Room).ToHashSet();
        return enemies.Where(x => !x.IsAvoided && near.Contains(x.Room)).OrderBy(x => x.Room != moment.Room).ThenBy(x => x.Distance).FirstOrDefault();
    }

    private bool IsUnseen(int room) => !this.visits.ContainsKey(room);

    private DeepDungeonGoal? LookAround(DeepDungeonMoment moment)
    {
        if (this.Go(moment, DeepDungeonGoalKind.Explore, this.IsUnseen) is { } unseen)
            return unseen;
        // Everything was seen, so it goes to where it was longest ago.
        return this.visits.Where(x => x.Key != moment.Room).OrderBy(x => x.Value)
            .Select(x => this.Go(moment, DeepDungeonGoalKind.Search, y => y == x.Key)).FirstOrDefault(x => x is not null);
    }

    private DeepDungeonGoal? Go(DeepDungeonMoment moment, DeepDungeonGoalKind kind, Func<int, bool> fits)
    {
        if (fits(moment.Room) && !this.blocked.Contains(moment.Room))
            return new DeepDungeonGoal(kind, []);
        var way = moment.Map.WayTo(moment.Room, fits, this.blocked);
        return way.Count == 0 ? null : new DeepDungeonGoal(kind, way);
    }
}
