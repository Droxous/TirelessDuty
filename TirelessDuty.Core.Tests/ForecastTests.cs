namespace TirelessDuty.Core.Tests;

public class ForecastTests
{
    private static readonly RunRecord Run = new() { Duty = 4, Name = "Sastasha", Mode = EntryMode.Support, Seconds = 600, Success = true };

    [Fact]
    public void ComesFromTheSameDuties()
    {
        RunRecord[] history = [Run, Run with { Seconds = 1200 }, Run with { Seconds = 9, Success = false }, Run with { Mode = EntryMode.Trust, Seconds = 5000 },
            Run with { Mode = EntryMode.Matched, Roulette = 5, Seconds = 1000, Waited = 200 }];
        var forecast = Forecast.Of([(PlanEntry.Duty(4, EntryMode.Support), 2), (PlanEntry.Roulette(5), 1), (PlanEntry.Duty(9, EntryMode.Support), 3)], history);
        Assert.Equal(new Forecast(TimeSpan.FromMinutes(50), 3, false), forecast);
        // A duty that only came up in a roulette says nothing about queueing for it alone.
        Assert.Equal(1, Forecast.Of([(PlanEntry.Duty(4, EntryMode.Matched), 1)], history).Unknown);
        Assert.True(Forecast.Of([(PlanEntry.Leveling(EntryMode.Support, 90), 1)], history).IsOpen);
        Assert.Equal(new Forecast(default, 0, false), Forecast.Of([(PlanEntry.Duty(4, EntryMode.Support), 0)], history));
    }

    [Fact]
    public void OldRunsDoNotCount()
    {
        var history = Enumerable.Repeat(Run with { Seconds = 9000 }, 5).Concat(Enumerable.Repeat(Run, 10)).ToList();
        Assert.Equal(10, Forecast.Of([(PlanEntry.Duty(4, EntryMode.Support), 1)], history).Time.TotalMinutes);
    }

    [Fact]
    public void SumsUpEachDuty()
    {
        var byDuty = RunTotals.ByDuty([Run, Run with { Duty = 5, Name = "Other" }, Run with { Duty = 5, Name = "Other", Experience = 900, Seconds = 1200 }]);
        Assert.Equal(["Other", "Sastasha"], byDuty.Select(x => x.Name));
        Assert.Equal(1800, byDuty[0].Totals.ExperiencePerHour);
        Assert.Equal(0, RunTotals.Of([]).ExperiencePerHour);
    }

    [Fact]
    public void WritesATable()
    {
        var lines = RunTable.Write([Run with { Name = "The \"Best\", ever", Character = "A B" }]).Split('\n');
        Assert.Equal(lines[0].Split(',').Length, lines[1].Split(',').Length - 1);
        Assert.Contains("\"The \"\"Best\"\", ever\",Support,", lines[1]);
        Assert.EndsWith(",yes,\"A B\"", lines[1]);
    }
}
