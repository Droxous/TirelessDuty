using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class DeepDungeonWalkTests
{
    private const DeepDungeonRoom Seen = DeepDungeonRoom.Revealed;

    /// <summary>
    /// 0 - 1 - 2
    ///     |
    ///     6 - 7
    /// The passage is in 7, the way back in 2. The character starts in 0.
    /// </summary>
    private static readonly DeepDungeonMap Map = Draw(
        (0, DeepDungeonRoom.East | DeepDungeonRoom.Home | Seen), (1, DeepDungeonRoom.West | DeepDungeonRoom.East | DeepDungeonRoom.South | Seen),
        (2, DeepDungeonRoom.West | DeepDungeonRoom.Return), (6, DeepDungeonRoom.North | DeepDungeonRoom.East), (7, DeepDungeonRoom.West | DeepDungeonRoom.Passage));

    [Fact]
    public void FindsTheShortestWay()
    {
        Assert.Equal([1, 6, 7], Map.WayTo(0, x => x == 7));
        Assert.Empty(Map.WayTo(0, x => x == 12));
        Assert.Empty(Map.WayTo(0, x => x == 7, new HashSet<int> { 6 }));
    }

    [Fact]
    public void KnowsWhenThePassageIsCutOff()
    {
        var walk = Walk(false, 0);
        var open = At(1) with { IsPassageOpen = true };
        Assert.False(walk.IsCutOff(open));
        walk.Block(6);
        Assert.True(walk.IsCutOff(open));
        Assert.False(walk.IsCutOff(At(1)));
        Assert.False(walk.IsCutOff(open with { SomebodyIsDead = true }));
        walk.Unblock();
        Assert.False(walk.IsCutOff(open));
        walk.Block(2);
        Assert.False(walk.IsCutOff(open));
    }

    [Fact]
    public void KnowsARoomFromItsNeighbor()
    {
        var map = Draw((4, DeepDungeonRoom.South | DeepDungeonRoom.East));
        // The open side at the edge of the map leads nowhere.
        Assert.Equal([9], map.Next(4));
        Assert.Equal([4], map.Next(9));
        Assert.Empty(map.Next(5));
        Assert.Empty(map.Next(-1));
    }

    [Fact]
    public void ExploresTheNearestRoomsFirst()
    {
        var walk = Walk(false, 0);
        var way = new List<int>();
        var room = 0;
        while (walk.Choose(At(room)) is { Kind: DeepDungeonGoalKind.Explore } goal && way.Count < 20)
        {
            room = goal.Way[0];
            walk.Visit(room);
            way.Add(room);
        }

        // South is looked at before east, and 2 lies on the way back.
        Assert.Equal([1, 6, 7, 6, 1, 2], way);
    }

    [Fact]
    public void GoesDownAsSoonAsThePassageIsOpen()
    {
        var walk = Walk(false, 0);
        Assert.Equal(DeepDungeonGoalKind.Explore, walk.Choose(At(0))!.Kind);
        var goal = walk.Choose(At(0) with { IsPassageOpen = true })!;
        Assert.Equal(DeepDungeonGoalKind.Passage, goal.Kind);
        Assert.Equal([1, 6, 7], goal.Way);
        Assert.Empty(walk.Choose(At(7) with { IsPassageOpen = true })!.Way);
    }

    [Fact]
    public void LooksForAPassageThatIsOpenButNotOnTheMap()
    {
        var map = Draw((0, DeepDungeonRoom.East | Seen), (1, DeepDungeonRoom.West | DeepDungeonRoom.South));
        Assert.Equal(DeepDungeonGoalKind.Explore, Walk(false, 0).Choose(new DeepDungeonMoment(map, 0) { IsPassageOpen = true })!.Kind);
    }

    [Fact]
    public void SeesEverythingFirstWhenItClears()
    {
        var walk = Walk(true, 0);
        Assert.Equal(DeepDungeonGoalKind.Explore, walk.Choose(At(0) with { IsPassageOpen = true })!.Kind);
        Assert.Equal(DeepDungeonGoalKind.Passage, Walk(true, 0, 1, 2, 6, 7).Choose(At(0) with { IsPassageOpen = true })!.Kind);
        Assert.True(walk.Hunts(At(0) with { IsPassageOpen = true }));
    }

    [Fact]
    public void NobodyIsLeftBehind()
    {
        var walk = Walk(false, 0);
        var moment = At(0) with { SomebodyIsDead = true, IsPassageOpen = true };
        Assert.Equal(DeepDungeonGoalKind.Explore, walk.Choose(moment)!.Kind);
        Assert.True(walk.Hunts(moment));
        var back = walk.Choose(moment with { IsReturnOpen = true })!;
        Assert.Equal(DeepDungeonGoalKind.Return, back.Kind);
        Assert.Equal([1, 2], back.Way);
        Assert.False(walk.Hunts(moment with { IsReturnOpen = true }));
    }

    [Fact]
    public void ReturnsToTheRoomItSawLongestAgo()
    {
        var goal = Walk(false, 2, 0, 1, 6, 7).Choose(At(7))!;
        Assert.Equal(DeepDungeonGoalKind.Search, goal.Kind);
        Assert.Equal([6, 1, 2], goal.Way);
    }

    [Fact]
    public void LeavesOutARoomWithoutAWay()
    {
        var walk = Walk(false, 0, 1);
        walk.Block(6);
        Assert.Equal([1, 2], walk.Choose(At(0))!.Way);
        walk.Visit(2);
        Assert.Equal(DeepDungeonGoalKind.Search, walk.Choose(At(2))!.Kind);
        Assert.True(walk.Unblock());
        Assert.False(walk.Unblock());
        Assert.Equal([1, 6], walk.Choose(At(2))!.Way);
    }

    [Fact]
    public void LeavesARoomThatHasNoWayInside()
    {
        var walk = Walk(false);
        Assert.Empty(walk.Choose(At(0))!.Way);
        walk.Block(0);
        Assert.Equal([1], walk.Choose(At(0))!.Way);
    }

    [Fact]
    public void HasNowhereToGoWithoutAMap() => Assert.Null(Walk(false, 0).Choose(new DeepDungeonMoment(Draw(), 0)));

    [Fact]
    public void FightsWhoCanBeReached()
    {
        var walk = Walk(false, 0);
        DeepDungeonEnemy[] enemies = [new(1, 7, 5, false), new(2, 1, 20, false), new(3, 0, 30, false), new(4, 0, 2, true)];
        Assert.Equal(3u, walk.ChooseEnemy(At(0), enemies)?.Id);
        Assert.Equal(2u, walk.ChooseEnemy(At(0), enemies.Where(x => x.Id != 3))?.Id);
        Assert.Null(walk.ChooseEnemy(At(0), enemies.Where(x => x.Id is 1 or 4)));
        Assert.Null(walk.ChooseEnemy(At(0) with { IsPassageOpen = true }, enemies));
    }

    [Fact]
    public void TakesTheLayoutTheCharacterIsIn()
    {
        var here = new DeepDungeonLayout(new Dictionary<int, DeepDungeonBox> { [3] = Box(-300, 200), [4] = Box(-240, 200) });
        var there = new DeepDungeonLayout(new Dictionary<int, DeepDungeonBox> { [3] = Box(300, -200) });
        Assert.Same(here, DeepDungeonLayout.Find([there, here], 3, new Vector3(-290, 0, 205)));
        Assert.Same(there, DeepDungeonLayout.Find([there, here], 3, new Vector3(320, 0, -200)));
        Assert.Null(DeepDungeonLayout.Find([there, here], 3, Vector3.Zero));
        Assert.Null(DeepDungeonLayout.Find([there, here], 9, new Vector3(-290, 0, 205)));
        Assert.Equal(4, here.RoomAt(new Vector3(-250, 0, 200)));
        Assert.Equal(-1, here.RoomAt(Vector3.Zero));
        Assert.Equal(-1, new DeepDungeonLayout(new Dictionary<int, DeepDungeonBox>()).RoomAt(Vector3.Zero));
    }

    [Fact]
    public void TriesOtherSpotsOfARoom()
    {
        var box = Box(100, 100);
        Assert.Equal(new Vector3(100, 5, 100), box.Spot(0, 5));
        Assert.Equal(5, Enumerable.Range(0, 5).Select(x => box.Spot(x, 5)).Distinct().Count());
        Assert.All(Enumerable.Range(0, 5), x => Assert.Equal(0, box.DistanceTo(box.Spot(x, 5))));
    }

    private static DeepDungeonBox Box(float x, float z) => new(new Vector3(x, 0, z), new Vector3(20, 5, 20));

    private static DeepDungeonMoment At(int room) => new(Map, room);

    private static DeepDungeonWalk Walk(bool clears, params int[] visited)
    {
        var walk = new DeepDungeonWalk(clears);
        foreach (var room in visited)
            walk.Visit(room);
        return walk;
    }

    private static DeepDungeonMap Draw(params (int Room, DeepDungeonRoom What)[] rooms)
    {
        var all = new DeepDungeonRoom[DeepDungeonMap.Size];
        foreach (var (room, what) in rooms)
            all[room] = what;
        return new DeepDungeonMap(all);
    }
}
