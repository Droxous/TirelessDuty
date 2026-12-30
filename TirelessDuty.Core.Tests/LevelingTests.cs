namespace TirelessDuty.Core.Tests;

public class LevelingTests
{
    private static readonly DutyInfo[] Duties =
    [
        Dungeon(1, 15, 0), Dungeon(2, 24, 0), Dungeon(3, 47, 0), Dungeon(1043, 50, 42), Dungeon(5, 50, 100), Dungeon(6, 71, 0, true), Dungeon(7, 80, 0, true), Dungeon(8, 79, 380, true),
        new(9, 9, "Trial", DutyKind.Trial) { RequiredLevel = 77, HasSupport = true },
    ];

    [Theory]
    [InlineData(14, null)]
    [InlineData(15, 1)]
    [InlineData(46, 2)]
    [InlineData(50, 1043)]
    [InlineData(78, 6)]
    [InlineData(80, 8)]
    public void PicksTheHighestThatGivesExperience(int level, int? expected) =>
        Assert.Equal((uint?)expected, Leveling.Choose(Duties, EntryMode.Support, level, 400, _ => true)?.Id);

    [Fact]
    public void LeavesOutWhatCannotBePlayed()
    {
        Assert.Equal(6u, Leveling.Choose(Duties, EntryMode.Support, 80, 300, _ => true)?.Id);
        Assert.Equal(2u, Leveling.Choose(Duties, EntryMode.Support, 47, 300, x => x.Id != 3)?.Id);
        Assert.Null(Leveling.Choose(Duties, EntryMode.Trust, 70, 300, _ => true));
    }

    [Fact]
    public void GoesOnUntilTheLevelIsReached()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Support, 30), PlanEntry.Duty(1, EntryMode.Support)], new StopRules(), DateTime.UnixEpoch);
        PlanFacts At(int level) => new(DateTime.UnixEpoch, level, 100, _ => true);
        for (var level = 27; level < 30; level++)
        {
            Assert.True(plan.Next(At(level)).Entry!.IsLeveling);
            plan.Finish(true);
        }

        Assert.False(plan.Next(At(30)).Entry!.IsLeveling);
        plan.Finish(true);
        Assert.Null(plan.Next(At(30)).Entry);
    }

    [Fact]
    public void AnEntryWithoutAnythingLeftIsNoFailure()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Trust, 100), PlanEntry.Duty(1, EntryMode.Support)], new StopRules(), DateTime.UnixEpoch);
        var facts = new PlanFacts(DateTime.UnixEpoch, 90, 100, _ => true);
        Assert.True(plan.Next(facts).Entry!.IsLeveling);
        plan.Complete();
        Assert.Equal(1u, plan.Next(facts).Entry!.Id);
        Assert.Equal(0, plan.Failed);
    }

    private static DutyInfo Dungeon(uint id, int level, int itemLevel, bool trust = false) =>
        new(id, id, $"Dungeon {id}", DutyKind.Dungeon) { RequiredLevel = level, RequiredItemLevel = itemLevel, HasSupport = true, HasTrust = trust };
}
