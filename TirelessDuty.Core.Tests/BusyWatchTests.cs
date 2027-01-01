namespace TirelessDuty.Core.Tests;

public class BusyWatchTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly BusyWatch watch = new();

    private List<(int Second, BusyAdvice Advice)> Play(int from, int to, bool isBusy = true, bool mayClose = true) =>
        [.. Enumerable.Range(from, to - from).Select(x => (x, this.watch.Update(Start.AddSeconds(x), isBusy, mayClose))).Where(x => x.Item2 != BusyAdvice.Wait)];

    [Fact]
    public void ClosesWindowsEveryMinuteAndThenGivesUp() =>
        Assert.Equal(
            [(60, BusyAdvice.CloseWindows), (120, BusyAdvice.CloseWindows), (180, BusyAdvice.CloseWindows), (240, BusyAdvice.CloseWindows), (300, BusyAdvice.GiveUp)],
            this.Play(0, 301));

    [Fact]
    public void StartsOverOnceTheCharacterIsFree()
    {
        Assert.Empty(this.Play(0, 59));
        Assert.Empty(this.Play(59, 60, isBusy: false));
        Assert.Empty(this.Play(60, 119));
        Assert.Equal([(120, BusyAdvice.CloseWindows)], this.Play(119, 122));
    }

    [Fact]
    public void LeavesTheWindowsOfADefeatedCharacterAlone() => Assert.Equal([(300, BusyAdvice.GiveUp)], this.Play(0, 301, mayClose: false));
}
