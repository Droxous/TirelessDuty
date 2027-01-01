using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class PlanTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly HashSet<byte> bonuses = [1, 2];

    private static readonly DutyInfo Dungeon = new(4, 1036, "Sastasha", DutyKind.Dungeon) { RequiredLevel = 15, HasSupport = true, AllowsUnrestricted = true };
    private static readonly DutyInfo Extreme = new(9, 9, "Extreme", DutyKind.Trial) { PartySize = 8, Tanks = 2, Healers = 2, IsHighEnd = true, RequiredItemLevel = 50 };
    private static readonly PlayerFacts Player = new() { Level = 50, ItemLevel = 60, Role = JobRole.Tank, Party = [JobRole.Tank] };

    private PlanFacts Facts(int minutes = 0, int level = 50, int slots = 100) => new(Start.AddMinutes(minutes), level, slots, this.bonuses.Contains);

    [Fact]
    public void DoesEveryRunOfEveryEntry()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support, 2), PlanEntry.Duty(5, EntryMode.Matched)], new StopRules(), Start);
        var done = new List<uint>();
        while (plan.Next(this.Facts()).Entry is { } entry)
        {
            done.Add(entry.Id);
            plan.Finish(true);
        }

        Assert.Equal([4u, 4u, 5u], done);
        Assert.Equal(3, plan.Completed);
    }

    [Fact]
    public void LeavesOutRoulettesWithoutBonus()
    {
        this.bonuses.Remove(1);
        var plan = new RunPlan([PlanEntry.Roulette(1), PlanEntry.Roulette(2)], new StopRules(), Start);
        Assert.Equal(2u, plan.Next(this.Facts()).Entry?.Id);
        plan.Finish(true);
        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void GoesOnWithoutWhatTheGameRefuses()
    {
        var plan = new RunPlan([PlanEntry.Roulette(1, false), PlanEntry.Roulette(2, false)], new StopRules { Repeat = true }, Start);
        plan.Next(this.Facts());
        plan.Skip();
        Assert.Equal(2u, plan.Next(this.Facts()).Entry?.Id);
        plan.Finish(true);
        Assert.Equal(2u, plan.Next(this.Facts()).Entry?.Id);
        plan.Skip();
        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void AListWithoutBonusesDoesNotGoRoundForever()
    {
        this.bonuses.Clear();
        var plan = new RunPlan([PlanEntry.Roulette(1)], new StopRules { Repeat = true }, Start);
        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void TenFloorsOfAnEntryAreNoWholeRun()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support)], new StopRules { Repeat = true, Runs = 2 }, Start);
        for (var i = 0; i < 6; i++)
        {
            Assert.NotNull(plan.Next(this.Facts()).Entry);
            plan.Finish(true, i % 3 == 2);
        }

        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void StartsOverUntilARuleStopsIt()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support)], new StopRules { Repeat = true, Runs = 5, Level = 60, Minutes = 30 }, Start);
        for (var i = 0; i < 5; i++)
        {
            Assert.NotNull(plan.Next(this.Facts()).Entry);
            Assert.Null(plan.Next(this.Facts(minutes: 30)).Entry);
            Assert.Null(plan.Next(this.Facts(level: 60)).Entry);
            Assert.Null(plan.Next(this.Facts(slots: 4)).Entry);
            plan.Finish(true);
        }

        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void StopsAfterFailuresInARow()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support, 9)], new StopRules(), Start);
        plan.Finish(false);
        plan.Finish(true);
        plan.Finish(false);
        Assert.NotNull(plan.Next(this.Facts()).Entry);
        plan.Finish(false);
        Assert.Null(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void ADutyThatKeepsFailingDoesNotEndTheList()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support, 9), PlanEntry.Duty(5, EntryMode.Support)], new StopRules(), Start);
        plan.Next(this.Facts());
        plan.Finish(false);
        Assert.Equal(4u, plan.Next(this.Facts()).Entry?.Id);
        plan.Finish(false);
        Assert.Equal(5u, plan.Next(this.Facts()).Entry?.Id);
        plan.Finish(true);
        Assert.Contains("2 runs", plan.Next(this.Facts()).Reason);
        Assert.True(plan.Next(this.Facts()).IsOver);
    }

    [Fact]
    public void AFailedWayInIsTriedAgainLater()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support), PlanEntry.Duty(5, EntryMode.Support)], new StopRules(), Start);
        Assert.Equal(4u, plan.Next(this.Facts()).Entry?.Id);
        Assert.True(plan.SetAside(Start));
        Assert.Equal(5u, plan.Next(this.Facts()).Entry?.Id);
        plan.Finish(true);
        var wait = plan.Next(this.Facts());
        Assert.False(wait.IsOver);
        Assert.Equal(Start.AddMinutes(5), wait.Again);
        Assert.Equal(4u, plan.Next(this.Facts(5)).Entry?.Id);
        Assert.True(plan.SetAside(Start.AddMinutes(5)));
        Assert.Equal(4u, plan.Next(this.Facts(10)).Entry?.Id);
        Assert.False(plan.SetAside(Start.AddMinutes(10)));
        Assert.True(plan.Next(this.Facts(20)).IsOver);
    }

    [Fact]
    public void AnotherDungeonGetsItsOwnTries()
    {
        var plan = new RunPlan([PlanEntry.Duty(4, EntryMode.Support, 9)], new StopRules(), Start);
        plan.Next(this.Facts());
        plan.Finish(false);
        plan.Finish(false);
        plan.Forgive();
        Assert.NotNull(plan.Next(this.Facts()).Entry);
    }

    [Fact]
    public void KnowsWhatTheGameRefuses()
    {
        Assert.Null(QueueRules.FindProblem(Dungeon, EntryMode.Support, Player));
        Assert.Null(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player with { Level = 14 }));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player with { IsUnlocked = false }));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player with { Role = JobRole.None }));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player with { LeadsParty = false }));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Matched, Player with { Party = [JobRole.Tank, JobRole.Tank] }));
        Assert.NotNull(QueueRules.FindProblem(Dungeon, EntryMode.Support, Player with { Party = [JobRole.Tank, JobRole.Healer] }));
        Assert.Null(QueueRules.FindProblem(Dungeon, EntryMode.Unrestricted, Player with { Party = [JobRole.Tank, JobRole.Tank] }));
    }

    [Fact]
    public void HighEndDutiesNeedAFullPartyOfYourOwn()
    {
        Assert.NotNull(QueueRules.FindProblem(Extreme, EntryMode.Matched, Player));
        JobRole[] full = [JobRole.Tank, JobRole.Tank, JobRole.Healer, JobRole.Healer, JobRole.Melee, JobRole.Melee, JobRole.Ranged, JobRole.Ranged];
        Assert.Null(QueueRules.FindProblem(Extreme, EntryMode.Matched, Player with { Party = full }));
    }

    [Theory]
    [InlineData(DutyKind.Dungeon, JobRole.Healer, EntryMode.Matched, true, DriveMode.Follow)]
    [InlineData(DutyKind.Dungeon, JobRole.Tank, EntryMode.Matched, true, DriveMode.Path)]
    [InlineData(DutyKind.Dungeon, JobRole.Tank, EntryMode.Matched, false, DriveMode.HandsOff)]
    [InlineData(DutyKind.Trial, JobRole.Tank, EntryMode.Matched, false, DriveMode.Arena)]
    [InlineData(DutyKind.Trial, JobRole.Melee, EntryMode.Matched, false, DriveMode.Follow)]
    [InlineData(DutyKind.AllianceRaid, JobRole.Tank, EntryMode.Matched, false, DriveMode.Follow)]
    [InlineData(DutyKind.Dungeon, JobRole.Melee, EntryMode.Support, true, DriveMode.Path)]
    [InlineData(DutyKind.Trial, JobRole.Melee, EntryMode.Unrestricted, false, DriveMode.Arena)]
    [InlineData(DutyKind.Dungeon, JobRole.Melee, EntryMode.Support, false, DriveMode.HandsOff)]
    public void ChoosesHowToPlay(DutyKind kind, JobRole role, EntryMode mode, bool path, DriveMode expected) =>
        Assert.Equal(expected, DriveRules.Choose(new DriveFacts(kind, role, mode, path, true, true)));

    [Fact]
    public void FollowsTheTankAndStaysWithOne()
    {
        Companion healer = new(1, JobRole.Healer, new Vector3(1, 0, 0), true);
        Companion first = new(2, JobRole.Tank, new Vector3(50, 0, 0), true);
        Companion second = new(3, JobRole.Tank, new Vector3(2, 0, 0), true);
        Assert.Equal(3u, Following.Choose([healer, first, second], 0)?.Id);
        Assert.Equal(2u, Following.Choose([healer, first, second], 2)?.Id);
        Assert.Equal(1u, Following.Choose([healer, first with { IsAlive = false }], 2)?.Id);
        Assert.Null(Following.Choose([], 2));
    }

    [Fact]
    public void WaitsForOthersButNotForever()
    {
        var pacer = new PartyPacer();
        Companion Behind(float distance) => new(1, JobRole.Healer, new Vector3(distance, 0, 0), true);
        Assert.True(pacer.MayWalk(Start, default, [Behind(25)]));
        Assert.False(pacer.MayWalk(Start, default, [Behind(31)]));
        Assert.False(pacer.MayWalk(Start.AddSeconds(5), default, [Behind(20)]));
        Assert.True(pacer.MayWalk(Start.AddSeconds(6), default, [Behind(14)]));
        Assert.False(pacer.MayWalk(Start.AddSeconds(7), default, [Behind(40)]));
        Assert.True(pacer.MayWalk(Start.AddSeconds(23), default, [Behind(40)]));
        Assert.True(pacer.MayWalk(Start.AddSeconds(60), default, [Behind(40)]));
        Assert.True(pacer.MayWalk(Start.AddSeconds(60), default, [Behind(90) with { IsAlive = false }]));
    }

    [Fact]
    public void AnswersForAutoDutyTheWayTirelessAsks()
    {
        var answers = new AutoDutyAnswers();
        Assert.Equal("Looping", answers.Get("Meta.AutoDutyModeEnum"));
        Assert.True(answers.Set("Meta.Unsynced", "True"));
        Assert.True(answers.Set("Meta.DutyModeEnum", "Regular"));
        Assert.Equal(EntryMode.Unrestricted, answers.Mode);
        Assert.True(answers.Set("Meta.Unsynced", "false"));
        Assert.Null(answers.Mode);
        Assert.True(answers.Set("Meta.DutyModeEnum", "Support"));
        Assert.Equal(EntryMode.Support, answers.Mode);
        Assert.True(answers.Set("Meta.DutyModeEnum", "Variant"));
        Assert.Equal(EntryMode.Variant, answers.Mode);
        Assert.False(answers.Set("Meta.DutyModeEnum", "Squadron"));
        Assert.Equal("Variant", answers.Get("Meta.DutyModeEnum"));
        Assert.Equal("", answers.Get("Nothing"));
        foreach (var (key, value) in new[] { ("AutoExitDuty", "True"), ("OnlyExitWhenDutyDone", "True"), ("LootTreasure", "False"), ("LootBossTreasureOnly", "False") })
        {
            Assert.True(answers.Set($"DutyConfig.{key}", value));
            Assert.Equal(value, answers.Get($"DutyConfig.{key}"));
        }
    }
}
