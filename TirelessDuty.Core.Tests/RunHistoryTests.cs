namespace TirelessDuty.Core.Tests;

public sealed class RunHistoryTests : IDisposable
{
    private readonly string file = Path.GetTempFileName();

    public void Dispose() => File.Delete(this.file);

    [Fact]
    public void ComesBackAfterARestart()
    {
        var run = new RunRecord { At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), Seconds = 900, Duty = 4, Name = "Sastasha", Mode = EntryMode.Trust, Job = 19, Success = true };
        new RunHistory(this.file).Add(run);
        File.AppendAllText(this.file, "{\"At\":\"20\n");
        new RunHistory(this.file).Add(run with { Deaths = 2 });
        Assert.Equal([run, run with { Deaths = 2 }], new RunHistory(this.file).Runs);
    }

    [Fact]
    public void FailedRunsDoNotCountForTheAverage()
    {
        var totals = RunTotals.Of([new() { Seconds = 600, Success = true }, new() { Seconds = 1200, Success = true }, new() { Seconds = 60, Deaths = 3 }]);
        Assert.Equal((3, 2, 3), (totals.Runs, totals.Done, totals.Deaths));
        Assert.Equal((15.0, 10.0, 31.0), (totals.Average.TotalMinutes, totals.Fastest.TotalMinutes, totals.Time.TotalMinutes));
        Assert.Equal(TimeSpan.Zero, RunTotals.Of([]).Average);
    }

    [Fact]
    public void FiltersByAnything()
    {
        var run = new RunRecord { Name = "Sastasha", Job = 19, Character = "A B", At = new DateTime(2026, 5, 1) };
        Assert.True(new RunFilter().Matches(run));
        Assert.True(new RunFilter { Name = " sasta", Job = 19, Character = "A B", Since = new DateTime(2026, 5, 1) }.Matches(run));
        Assert.False(new RunFilter { Job = 20 }.Matches(run));
        Assert.False(new RunFilter { Character = "C" }.Matches(run));
        Assert.False(new RunFilter { Since = new DateTime(2026, 5, 2) }.Matches(run));
    }
}
