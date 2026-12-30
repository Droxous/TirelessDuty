namespace TirelessDuty.Core.Tests;

public class CofferTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(0.1);
    private readonly CofferTries tries = new();
    private DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AFailedTryIsNotTheEnd()
    {
        this.tries.Seek(1, this.now);
        for (var i = 1; i < CofferTries.MostTries; i++)
        {
            this.tries.Tried(1);
            Assert.False(this.tries.GaveUp(1));
        }

        this.tries.Tried(1);
        Assert.True(this.tries.GaveUp(1));
        Assert.False(this.tries.GaveUp(2));
    }

    [Fact]
    public void OnlyTheTimeOnTheWayCounts()
    {
        for (var i = 0; i < 200; i++)
            this.tries.Seek(1, this.now += Tick);
        this.tries.Seek(1, this.now += TimeSpan.FromMinutes(5));
        Assert.False(this.tries.GaveUp(1));
        for (var i = 0; i < 100; i++)
            this.tries.Seek(1, this.now += Tick);
        Assert.True(this.tries.GaveUp(1));
        Assert.False(this.tries.WasTried(1));
    }

    [Fact]
    public void TheNextDutyStartsOver()
    {
        for (var i = 0; i < CofferTries.MostTries; i++)
            this.tries.Tried(1);
        this.tries.Clear();
        Assert.False(this.tries.GaveUp(1));
        Assert.False(this.tries.WasTried(1));
    }

    [Fact]
    public void ACutsceneDoesNotCountAsWaiting()
    {
        var loot = new BossLoot(TimeSpan.Zero, TimeSpan.FromSeconds(6));
        Assert.True(this.Seconds(loot, 60, isReady: false) >= 60);
        Assert.InRange(this.Seconds(loot, 60), 5.5, 6.5);
    }

    [Fact]
    public void ACofferThatNeverOpensDoesNotHoldItForever()
    {
        var loot = new BossLoot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5));
        loot.Observe(true);
        Assert.InRange(this.Seconds(loot, 200, opens: true), 70, 90);
        Assert.False(loot.IsDue);
    }

    [Fact]
    public void WithoutPatienceItIsOverAtOnce() => Assert.True(this.Seconds(new BossLoot(TimeSpan.Zero, TimeSpan.Zero), 10) < 0.5);

    private double Seconds(BossLoot loot, double most, bool isReady = true, bool opens = false)
    {
        var passed = 0.0;
        while (passed < most && !loot.Update(this.now += Tick, isReady, () => opens))
            passed += Tick.TotalSeconds;
        return passed;
    }
}
