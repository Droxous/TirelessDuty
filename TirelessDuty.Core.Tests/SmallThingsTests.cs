namespace TirelessDuty.Core.Tests;

public class SmallThingsTests
{
    private static readonly DateTime Monday = new(2026, 6, 1);

    [Fact]
    public void StartsOnceADayAndNotTooLate()
    {
        var timer = new StartTimer { On = true, Minute = 19 * 60 };
        var never = default(DateTime);
        Assert.False(timer.IsDue(Monday.AddHours(18.99), never));
        Assert.True(timer.IsDue(Monday.AddHours(19), never));
        Assert.True(timer.IsDue(Monday.AddHours(19.4), Monday.AddHours(-5)));
        Assert.False(timer.IsDue(Monday.AddHours(19.4), Monday.AddHours(19)));
        Assert.False(timer.IsDue(Monday.AddHours(19.5), never));
        timer.On = false;
        Assert.False(timer.IsDue(Monday.AddHours(19), never));
    }

    [Fact]
    public void ChangingItCountsForTheNextTime()
    {
        // The moment of the change counts as the last start.
        var timer = new StartTimer { On = true, Minute = 19 * 60 };
        Assert.False(timer.IsDue(Monday.AddHours(19.3), Monday.AddHours(19.25)));
        Assert.True(timer.IsDue(Monday.AddHours(19), Monday.AddHours(18)));
    }

    [Fact]
    public void TheDayIsTheOneItWasDueOn()
    {
        var timer = new StartTimer { On = true, Minute = (23 * 60) + 50, Days = [DayOfWeek.Monday] };
        Assert.True(timer.IsDue(Monday.AddHours(24.1), default));
        Assert.False(timer.IsDue(Monday.AddHours(48.1), default));
        Assert.False(timer.IsDue(Monday.AddHours(24.1), Monday.AddHours(23.9)));
    }

    [Fact]
    public void TheResetIsInTheTimeOfThePlayer() =>
        Assert.Equal((17 * 60) + 30, StartTimer.DailyReset(TimeZoneInfo.CreateCustomTimeZone("x", TimeSpan.FromHours(2.5), "x", "x"), Monday));

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/a", true)]
    [InlineData("http://discord.com/api/webhooks/1/a", false)]
    [InlineData("https://discord.com.evil.example/api/webhooks/1/a", false)]
    [InlineData("https://discord.com@evil.example/api/webhooks/1/a", false)]
    [InlineData("https://example.com/api/webhooks/1/a", false)]
    [InlineData("https://discord.com/other", false)]
    [InlineData("", false)]
    public void OnlySendsToDiscord(string address, bool works) => Assert.Equal(works, Webhook.FindProblem(address) is null);

    [Fact]
    public void MessagesCallNobody()
    {
        Assert.Contains("\"parse\":[]", Webhook.Write("@everyone"));
        Assert.True(Webhook.Write(new string('a', 5000)).Length < 2100);
    }

    [Fact]
    public void TheLogForgetsTheOldest()
    {
        var log = new LogBook();
        for (var i = 0; i < 2500; i++)
            log.Add(Monday, $"Line {i}", i % 2 == 0);
        Assert.Equal((2000, 2500, "Line 500"), (log.Lines.Count, log.Written, log.Lines[0].Text));
        Assert.Equal(["Line 2498"], log.Find(" line 2498", true).Select(x => x.Text));
        Assert.Empty(log.Find("line 2499", true));
    }
}
