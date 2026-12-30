namespace TirelessDuty.Core.Tests;

public class RunRequestTests
{
    private static readonly DutyInfo[] Duties =
    [
        new(4, 1036, "Sastasha", DutyKind.Dungeon) { HasSupport = true },
        new(28, 387, "Sastasha (Hard)", DutyKind.Dungeon),
        new(9, 1037, "The Tam-Tara Deepcroft", DutyKind.Dungeon) { HasSupport = true },
        new(50, 900, "Trial 7", DutyKind.Trial),
        new(60, 901, "The Sil'dihn Subterrane", DutyKind.Variant),
    ];

    [Theory]
    [InlineData("sastasha", 4, EntryMode.Support, 1)]
    [InlineData("Sastasha unrestricted 5", 4, EntryMode.Unrestricted, 5)]
    [InlineData("sastasha 5 players", 4, EntryMode.Matched, 5)]
    [InlineData("sastasha (hard) 2", 28, EntryMode.Unrestricted, 2)]
    [InlineData("tam-tara trust", 9, EntryMode.Trust, 1)]
    [InlineData("1037 3", 9, EntryMode.Support, 3)]
    [InlineData("trial 7", 50, EntryMode.Unrestricted, 1)]
    [InlineData("trial 7 3", 50, EntryMode.Unrestricted, 3)]
    [InlineData("subterrane", 60, EntryMode.Variant, 1)]
    public void FindsTheDuty(string text, uint id, EntryMode mode, int runs) =>
        Assert.Equal(PlanEntry.Duty(id, mode, runs), RunRequest.Read(text, Duties));

    [Fact]
    public void LevelsAllJobs()
    {
        Assert.Equal(PlanEntry.Leveling(EntryMode.Trust, 90) with { AllJobs = true }, RunRequest.Read("leveling all trust 90", []));
        Assert.False(RunRequest.Read("leveling 90", []).AllJobs);
    }

    [Fact]
    public void LevelsUntilALevel()
    {
        Assert.Equal(PlanEntry.Leveling(EntryMode.Trust, 90), RunRequest.Read("leveling trust 90", Duties));
        Assert.Equal(PlanEntry.Leveling(EntryMode.Support, 0), RunRequest.Read("leveling", Duties));
    }

    [Theory]
    [InlineData("")]
    [InlineData("the")]
    [InlineData("nowhere")]
    [InlineData("sastasha 0")]
    [InlineData("leveling players")]
    [InlineData("4711")]
    public void AsksWhenItIsNotClear(string text) => Assert.Throws<FormatException>(() => RunRequest.Read(text, Duties));
}
