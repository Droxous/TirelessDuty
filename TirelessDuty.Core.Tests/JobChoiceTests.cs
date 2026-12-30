namespace TirelessDuty.Core.Tests;

public class JobChoiceTests
{
    private const uint Paladin = 19;
    private const uint WhiteMage = 24;
    private const uint Bard = 23;
    private const uint BlueMage = 36;
    private const uint Carpenter = 8;

    private static readonly JobSet[] Sets =
        [new(1, Paladin, 90, 600), new(2, WhiteMage, 50, 100), new(3, Bard, 70, 400), new(4, BlueMage, 20, 50), new(5, Carpenter, 30, 50), new(6, Bard, 70, 420)];

    [Fact]
    public void LevelsTheLowestOrTheHighestFirst()
    {
        Assert.Equal(2, JobChoice.ForLeveling(Sets, 100, JobOrder.LowestFirst, 1)?.Gearset);
        Assert.Equal(1, JobChoice.ForLeveling(Sets, 100, JobOrder.HighestFirst, 2)?.Gearset);
        // The paladin is there already.
        Assert.Equal(6, JobChoice.ForLeveling(Sets, 90, JobOrder.HighestFirst, 2)?.Gearset);
        // Among equals nobody changes the gear.
        Assert.Equal(3, JobChoice.ForLeveling(Sets, 90, JobOrder.HighestFirst, 3)?.Gearset);
        Assert.Null(JobChoice.ForLeveling(Sets, 50, JobOrder.LowestFirst, 1));
    }

    [Fact]
    public void FindsTheRoleInNeed()
    {
        Assert.Equal(6, JobChoice.ForRole(Sets, RoleNeed.Damage, 50, 0, 1)?.Gearset);
        Assert.Equal(3, JobChoice.ForRole(Sets, RoleNeed.Damage, 50, 0, 3)?.Gearset);
        Assert.Null(JobChoice.ForRole(Sets, RoleNeed.Healer, 60, 0, 1));
        Assert.Null(JobChoice.ForRole(Sets, RoleNeed.Tank, 90, 610, 1));
        Assert.Null(JobChoice.ForRole(Sets, RoleNeed.Unknown, 1, 0, 1));
        Assert.Null(JobChoice.ForRole(Sets, RoleNeed.Nobody, 1, 0, 1));
    }

    [Fact]
    public void AnEmptyListOfNeedsSaysNothing()
    {
        Assert.Equal(RoleNeed.Unknown, JobChoice.ReadNeed(new byte[11], 1));
        byte[] needs = [3, 0, 1, 2, 3, 9];
        Assert.Equal([RoleNeed.Unknown, RoleNeed.Tank, RoleNeed.Healer, RoleNeed.Damage, RoleNeed.Nobody, RoleNeed.Unknown, RoleNeed.Unknown],
            Enumerable.Range(0, 7).Select(x => JobChoice.ReadNeed(needs, x)));
    }

    [Fact]
    public void LevelingWithAllJobsEndsWhenNoneIsLeft()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Support, 90) with { AllJobs = true }], new StopRules(), DateTime.UnixEpoch);
        // The job that is worn doesn't matter.
        var facts = new PlanFacts(DateTime.UnixEpoch, 95, 100, _ => true) { HasJobToLevel = _ => true };
        for (var i = 0; i < 3; i++)
        {
            Assert.NotNull(plan.Next(facts).Entry);
            plan.Finish(true);
        }

        Assert.Null(plan.Next(facts with { HasJobToLevel = _ => false }).Entry);
    }

    [Fact]
    public void LevelingEndsAtWhatTheGameAllows()
    {
        var plan = new RunPlan([PlanEntry.Leveling(EntryMode.Support, 100)], new StopRules(), DateTime.UnixEpoch);
        var facts = new PlanFacts(DateTime.UnixEpoch, 70, 100, _ => true);
        Assert.NotNull(plan.Next(facts).Entry);
        Assert.Null(plan.Next(facts with { MostLevel = 70 }).Entry);
    }
}
