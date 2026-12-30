namespace TirelessDuty.Core.Tests;

public class WatchTests
{
    private static readonly DateTime Start = DateTime.UnixEpoch;

    [Fact]
    public void GoesAfterEnemiesThatNobodyHits()
    {
        var watch = new FightWatch();
        Assert.False(watch.Observe(Start, true, false, 100));
        Assert.False(watch.Observe(Start.AddSeconds(24), true, false, 100));
        Assert.True(watch.Observe(Start.AddSeconds(26), true, false, 100));
        // Not for ever, since something else may be missing.
        Assert.False(watch.Observe(Start.AddSeconds(50), true, false, 100));
        Assert.True(watch.Observe(Start.AddSeconds(70), true, false, 100));
        Assert.False(watch.Observe(Start.AddSeconds(71), true, false, 90));
        Assert.False(watch.Observe(Start.AddSeconds(90), true, false, 90));
    }

    [Fact]
    public void ABossMayTakeLonger()
    {
        var watch = new FightWatch();
        watch.Observe(Start, true, true, 100);
        Assert.False(watch.Observe(Start.AddSeconds(60), true, true, 100));
        Assert.True(watch.Observe(Start.AddSeconds(95), true, true, 100));
    }

    [Fact]
    public void ANewFightStartsOver()
    {
        var watch = new FightWatch();
        watch.Observe(Start, true, false, 100);
        watch.Observe(Start.AddSeconds(20), false, false, 0);
        Assert.False(watch.Observe(Start.AddSeconds(30), true, false, 100));
    }

    [Fact]
    public void OnlyManyErrorsAreTooMany()
    {
        var watch = new ErrorWatch();
        for (var i = 0; i < 20; i++)
            Assert.False(watch.Add(Start.AddMinutes(i)));
        var later = Start.AddHours(1);
        Assert.Equal([false, false, false, false, true], Enumerable.Range(0, 5).Select(x => watch.Add(later.AddSeconds(2 * x))).ToArray());
        Assert.True(watch.IsWaiting(later.AddSeconds(9)));
        Assert.False(watch.IsWaiting(later.AddSeconds(11)));
    }
}
