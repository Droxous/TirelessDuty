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
    public void TheLevelOfTheGearsetCounts()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Trust, 100) with { Gearset = 3 }, PlanEntry.Duty(1, EntryMode.Support)], new StopRules(), DateTime.UnixEpoch);
        // The job of the moment is there already, but the one of the gearset isn't.
        var facts = new PlanFacts(DateTime.UnixEpoch, 100, 100, _ => true) { LevelOf = x => x == 3 ? 99 : 0 };
        Assert.True(plan.Next(facts).Entry!.IsLeveling);
        Assert.Equal(1u, plan.Next(facts with { LevelOf = _ => 100 }).Entry!.Id);
        Assert.Equal(0, plan.Failed);
    }

    [Fact]
    public void AListThatStartsOverEndsWhenAllGearsetsAreThere()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Trust, 90) with { Gearset = 3 }, PlanEntry.Leveling(EntryMode.Trust, 90) with { Gearset = 4 }],
            new StopRules { Repeat = true }, DateTime.UnixEpoch);
        Assert.Null(plan.Next(new PlanFacts(DateTime.UnixEpoch, 50, 100, _ => true) { LevelOf = _ => 90 }).Entry);
    }

    [Fact]
    public void TheLevelToStopAtIsNotForAllJobs()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Support, 90) with { AllJobs = true }, PlanEntry.Duty(1, EntryMode.Support)], new StopRules { Level = 90 }, DateTime.UnixEpoch);
        var facts = new PlanFacts(DateTime.UnixEpoch, 100, 100, _ => true) { HasJobToLevel = _ => true };
        Assert.True(plan.Next(facts).Entry!.AllJobs);
        Assert.Contains("level 100", plan.Next(facts with { HasJobToLevel = _ => false }).Reason);
    }

    private static DutyInfo Dungeon(uint id, int level, int itemLevel, bool trust = false) =>
        new(id, id, $"Dungeon {id}", DutyKind.Dungeon) { RequiredLevel = level, RequiredItemLevel = itemLevel, HasSupport = true, HasTrust = trust };
}
