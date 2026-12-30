using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class WaySearchTests
{
    private static readonly Vector3 Start = new(0, 0, 0);
    private static readonly Vector3 Goal = new(100, 0, 0);

    private readonly WaySearch search = new();

    [Fact]
    public void TriesEveryKindOneAfterTheOther()
    {
        foreach (var kind in (WayKind[])[WayKind.Walk, WayKind.Jumps, WayKind.AsFarAsPossible, WayKind.Walk])
        {
            Assert.Equal(kind, this.search.Next(Goal, Start));
            Assert.False(this.search.GotCloser(Start));
        }
    }

    [Fact]
    public void StartsOverWhenItGotCloser()
    {
        this.search.Next(Goal, Start);
        this.search.GotCloser(Start);
        Assert.Equal(WayKind.Jumps, this.search.Next(Goal, Start));
        Assert.True(this.search.GotCloser(new(50, 0, 0)));
        Assert.Equal(WayKind.Walk, this.search.Next(Goal, new(50, 0, 0)));
    }

    [Fact]
    public void KeepsTheWayToSomeoneWhoWalks()
    {
        Assert.True(WaySearch.KeepsWay(Goal, Goal + new Vector3(1.5f, 0, 0), TimeSpan.FromMinutes(1)));
        Assert.True(WaySearch.KeepsWay(Goal, Goal + new Vector3(5, 0, 0), TimeSpan.FromSeconds(0.5)));
        Assert.False(WaySearch.KeepsWay(Goal, Goal + new Vector3(5, 0, 0), TimeSpan.FromSeconds(1)));
        Assert.False(WaySearch.KeepsWay(Goal, Goal + new Vector3(20, 0, 0), TimeSpan.Zero));
    }

    [Fact]
    public void AStepAsideDoesNotStartOver()
    {
        this.search.Next(Goal, Start);
        this.search.GotCloser(Start);
        Assert.Equal(WayKind.Jumps, this.search.Next(Goal + new Vector3(1, 0, 0), Start));
        Assert.Equal(WayKind.Walk, this.search.Next(Goal + new Vector3(3, 0, 0), Start));
    }

    [Fact]
    public void WalkingBackAndForthIsNoProgress()
    {
        this.search.Next(Goal, Start);
        Assert.True(this.search.GotCloser(new(50, 0, 0)));
        Assert.False(this.search.GotCloser(new(20, 0, 0)));
        Assert.False(this.search.GotCloser(new(51, 0, 0)));
    }

    [Fact]
    public void AnotherGoalStartsFromTheBeginning()
    {
        this.search.Next(Goal, Start);
        this.search.GotCloser(Start);
        Assert.Equal(WayKind.Walk, this.search.Next(new(0, 0, 9), Start));
    }
}
