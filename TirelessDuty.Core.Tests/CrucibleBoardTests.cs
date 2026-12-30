using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class CrucibleBoardTests
{
    private static readonly Vector2 Arena = new(120, -420);

    /// <summary>0 start, then left over an elite and a chest or right over an enemy and a camp, then a shop and the boss.</summary>
    private static readonly CrucibleBoard Board = new(
    [
        Stop(0, CrucibleStopKind.Start, 0, 0), Stop(1, CrucibleStopKind.Elite, -5, -8), Stop(2, CrucibleStopKind.Enemy, 5, -8),
        Stop(3, CrucibleStopKind.Treasure, -5, -16), Stop(4, CrucibleStopKind.Camp, 5, -16), Stop(5, CrucibleStopKind.Shop, 0, -24),
        Stop(6, CrucibleStopKind.Boss, 0, -32),
    ], [(0, 1), (0, 2), (1, 3), (2, 4), (3, 5), (4, 5), (5, 6)]);

    [Fact]
    public void TheWayFitsTheChoice()
    {
        Assert.Equal([2, 4, 5, 6], Way(CrucibleWay.Safe));
        Assert.Equal([1, 3, 5, 6], Way(CrucibleWay.Points));
        Assert.Equal(Way(CrucibleWay.Safe), Way(CrucibleWay.Path));
    }

    [Fact]
    public void KnowsWhetherABoardMakesSense()
    {
        Assert.True(Board.IsComplete);
        Assert.False(new CrucibleBoard(Board.Stops, [(0, 1), (1, 3)]).IsComplete);
        Assert.False(new CrucibleBoard([], []).IsComplete);
    }

    [Fact]
    public void CirclesEndSomewhere()
    {
        var circle = new CrucibleBoard(Board.Stops, [(0, 1), (1, 0), (1, 1), (1, 77)]);
        Assert.False(circle.IsComplete);
        Assert.Equal(1, circle.Choose(circle.StopAt(Vector2.Zero)!, CrucibleWay.Safe)!.Id);
    }

    [Fact]
    public void ACampOnlyCountsBeforeTheNextFight()
    {
        Assert.True(Board.HasCampAhead(At(2)));
        Assert.False(Board.HasCampAhead(At(0)));
        Assert.False(Board.HasCampAhead(At(3)));
    }

    [Fact]
    public void ArenasAreNoSquares()
    {
        Assert.Null(Board.StopAt(Arena));
        Assert.Equal(5, Board.StopAt(new Vector2(1, -23))!.Id);
    }

    [Fact]
    public void PlacesWithoutAMarkerAreEstimated()
    {
        (int, float)[] rows = [(1, -75f), (8, -17f), (9, -9f)];
        Assert.Equal(-1f, CrucibleBoard.Estimate(rows, 10));
        Assert.Equal(-17f, CrucibleBoard.Estimate(rows, 8));
        Assert.Null(CrucibleBoard.Estimate(rows[..1], 10));
        Assert.Null(CrucibleBoard.Estimate([], 10));
    }

    [Fact]
    public void WalksOnOnceASquareIsDone()
    {
        var play = new Play(CrucibleWay.Safe);
        play.Pass(3);
        Assert.Equal(2, play.Goal);

        // The window before the fight isn't the fight.
        play.Position = At(2).At;
        play.Pass(3, isBusy: true);
        play.Pass(10);
        Assert.Equal(2, play.Goal);

        play.Position = Arena;
        play.Pass(60);
        Assert.Equal(2, play.Goal);

        play.Position = At(2).At + new Vector2(2, 1);
        play.Pass(3);
        Assert.Equal(4, play.Goal);

        play.Position = At(4).At;
        play.Pass(4);
        Assert.Equal(4, play.Goal);
        play.Pass(4, isBusy: true);
        Assert.Equal(4, play.Goal);
        play.Pass(3);
        Assert.Equal(5, play.Goal);
    }

    [Fact]
    public void AFightDoesntCountForAnotherSquare()
    {
        var play = new Play(CrucibleWay.Safe) { Position = At(4).At };
        play.Pass(7);
        Assert.Equal(5, play.Goal);

        play.Position = Arena;
        play.Pass(30);
        play.Position = At(4).At;
        play.Pass(30);
        Assert.Equal(5, play.Goal);
    }

    [Fact]
    public void EndsAfterTheBoss()
    {
        var play = new Play(CrucibleWay.Safe) { Position = At(6).At };
        play.Pass(20);
        Assert.Equal(6, play.Goal);
        play.Position = Arena;
        play.Pass(20);
        play.Position = At(6).At;
        play.Pass(3);
        Assert.Null(play.Goal);
        Assert.True(play.Walk.IsAtEnd);
    }

    [Fact]
    public void PathsStayInStepWithTheGame()
    {
        var path = new DutyPath(1339, "Board",
        [
            Step(StepKind.Move), Step(StepKind.Wait), Step(StepKind.Boss), Step(StepKind.Wait), Step(StepKind.Move), Step(StepKind.Boss), Step(StepKind.WaitFor),
        ]);
        Assert.Equal(2, CruciblePaths.After(path, 0, true));
        Assert.Equal(5, CruciblePaths.After(path, 3, true));
        Assert.Null(CruciblePaths.After(path, 2, true));
        Assert.Null(CruciblePaths.After(path, 6, true));
        Assert.Equal(3, CruciblePaths.After(path, 2, false));
        Assert.Null(CruciblePaths.After(path, 3, false));
        Assert.Null(CruciblePaths.After(path, 7, false));
    }

    private static PathStep Step(StepKind kind) => new(kind);

    private static CrucibleStop Stop(int id, CrucibleStopKind kind, float x, float z) => new(id, kind, new Vector2(x, z));

    private static CrucibleStop At(int id) => Board.Stops.First(x => x.Id == id);

    private static int[] Way(CrucibleWay way)
    {
        var ids = new List<int>();
        for (var stop = Board.Choose(At(0), way); stop is not null; stop = Board.Choose(stop, way))
            ids.Add(stop.Id);
        return [.. ids];
    }

    private sealed class Play(CrucibleWay way)
    {
        private DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public CrucibleWalk Walk { get; } = new(Board, way);

        public Vector2 Position { get; set; }

        public int? Goal => this.Walk.Goal?.Id;

        public void Pass(double seconds, bool isBusy = false)
        {
            for (var i = 0; i < seconds * 10; i++)
            {
                this.now = this.now.AddMilliseconds(100);
                if (Board.StopAt(this.Position) is null)
                    this.Walk.InArena();
                else
                    this.Walk.OnBoard(this.now, this.Position, isBusy);
            }
        }
    }
}
