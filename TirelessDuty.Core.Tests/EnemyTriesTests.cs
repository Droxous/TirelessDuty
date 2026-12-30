namespace TirelessDuty.Core.Tests;

public class EnemyTriesTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly EnemyTries tries = new();

    [Fact]
    public void GivesUpAfterTheLastTry()
    {
        for (var i = 1; i < EnemyTries.MostTries; i++)
            Assert.False(this.tries.Failed(1, Now));
        Assert.False(this.tries.GaveUp(1, Now));
        Assert.True(this.tries.Failed(1, Now));
        Assert.True(this.tries.GaveUp(1, Now));
        Assert.False(this.tries.GaveUp(2, Now));
    }

    [Fact]
    public void TriesAgainLater()
    {
        for (var i = 0; i < EnemyTries.MostTries; i++)
            this.tries.Failed(1, Now);
        var later = Now + EnemyTries.Forgotten;
        Assert.False(this.tries.GaveUp(1, later));
        Assert.False(this.tries.Failed(1, later));
        Assert.False(this.tries.GaveUp(1, later));
    }

    [Fact]
    public void TheNextDutyStartsOver()
    {
        for (var i = 0; i < EnemyTries.MostTries; i++)
            this.tries.Failed(1, Now);
        this.tries.Clear();
        Assert.False(this.tries.GaveUp(1, Now));
    }
}
