namespace TirelessDuty.Core.Tests;

public class DeepDungeonTests
{
    private const uint Palace1 = 174;
    private const uint Palace51 = 204;
    private const uint Palace61 = 205;
    private const uint Heaven1 = 540;

    private static readonly DeepDungeon Palace = DeepDungeonFloors.All[0];
    private static readonly DeepDungeon Orthos = DeepDungeonFloors.All[2];

    [Theory]
    [InlineData(174, 1, 1)]
    [InlineData(178, 1, 41)]
    [InlineData(204, 1, 51)]
    [InlineData(218, 1, 191)]
    [InlineData(549, 2, 91)]
    [InlineData(897, 3, 1)]
    [InlineData(1041, 4, 91)]
    public void KnowsTheFloorsOfADuty(uint duty, int dungeon, int first)
    {
        var set = DeepDungeonFloors.Find(duty)!;
        Assert.Equal((dungeon, first, first + 9), (set.Dungeon.Id, set.First, set.Last));
        Assert.Equal(duty, set.Duty);
        Assert.Null(DeepDungeonFloors.Find(1063));
    }

    [Fact]
    public void TheLastFloorHasNoBoss()
    {
        Assert.Equal(200, Palace.LastFloor);
        Assert.True(Palace.IsBossFloor(190));
        Assert.False(Palace.IsBossFloor(199));
        Assert.False(Palace.IsBossFloor(200));
        Assert.True(Orthos.IsBossFloor(99));
        Assert.False(Orthos.IsBossFloor(100));
        Assert.False(Orthos.IsBossFloor(89));
    }

    [Fact]
    public void GoesThroughWholeSets()
    {
        var entry = Entry(Palace51, 75);
        Assert.Equal((51, 80), (DeepDungeonFloors.RangeOf(entry)!.Value.From.First, DeepDungeonFloors.RangeOf(entry)!.Value.To.Last));
        Assert.False(DeepDungeonFloors.IsWhole(entry, Palace61));
        Assert.True(DeepDungeonFloors.IsWhole(entry, 206));
        Assert.True(DeepDungeonFloors.IsWhole(Entry(Palace51, 0), Palace51));
        // A last floor before the first one, or behind the end of the dungeon.
        Assert.Equal(60, DeepDungeonFloors.RangeOf(Entry(Palace51, 10))!.Value.To.Last);
        Assert.Equal(200, DeepDungeonFloors.RangeOf(Entry(Palace51, 999))!.Value.To.Last);
        Assert.True(DeepDungeonFloors.IsWhole(PlanEntry.Duty(4, EntryMode.Support), 4));
    }

    [Fact]
    public void RefusesASaveWithOtherFloors()
    {
        var entry = Entry(Palace51, 70);
        Assert.Null(DeepDungeonFloors.FindProblem(entry, Palace51));
        Assert.Null(DeepDungeonFloors.FindProblem(entry, Palace61));
        Assert.Contains("floors 1 to 10", DeepDungeonFloors.FindProblem(entry, Palace1));
        Assert.Contains("floors 71 to 80", DeepDungeonFloors.FindProblem(entry, 206));
        Assert.Contains("Another duty", DeepDungeonFloors.FindProblem(entry, Heaven1));
        Assert.Contains("Another duty", DeepDungeonFloors.FindProblem(entry, 4));
    }

    [Fact]
    public void ASaveThatFitsNeverStartsOver()
    {
        var done = Palace.SetOf(60);
        Assert.True(DeepDungeonFloors.HasToStartOver(Entry(Palace51, 60), done));
        Assert.False(DeepDungeonFloors.HasToStartOver(Entry(Palace61, 0), done));
        Assert.False(DeepDungeonFloors.HasToStartOver(Entry(Palace51, 100), done));
        Assert.True(DeepDungeonFloors.HasToStartOver(Entry(207, 0), done));
        Assert.True(DeepDungeonFloors.HasToStartOver(Entry(Palace51, 200), Palace.SetOf(200)));
        Assert.False(DeepDungeonFloors.HasToStartOver(Entry(Heaven1, 0), done));
    }

    [Fact]
    public void AnEntryStaysUntilItsLastFloor()
    {
        var plan = new RunPlan([Entry(Palace51, 70)], new StopRules(), DateTime.UnixEpoch);
        var facts = new PlanFacts(DateTime.UnixEpoch, 60, 100, _ => false);
        Assert.Equal(Palace51, plan.Next(facts).Entry?.Id);
        plan.Finish(true, DeepDungeonFloors.IsWhole(plan.Current!, Palace51));
        Assert.Equal(Palace51, plan.Next(facts).Entry?.Id);
        plan.Finish(true, DeepDungeonFloors.IsWhole(plan.Current!, Palace61));
        Assert.Null(plan.Next(facts).Entry);
        Assert.Equal(2, plan.Completed);
    }

    [Fact]
    public void OnlyForDeepDungeons()
    {
        var duty = new DutyInfo(Palace1, 561, "Palace", DutyKind.DeepDungeon) { RequiredLevel = 1 };
        var player = new PlayerFacts { Level = 20, Role = JobRole.Tank, Party = [JobRole.Tank, JobRole.Tank, JobRole.Tank] };
        Assert.Null(QueueRules.FindProblem(duty, EntryMode.DeepDungeon, player));
        Assert.NotNull(QueueRules.FindProblem(duty, EntryMode.Matched, player));
        Assert.NotNull(QueueRules.FindProblem(duty, EntryMode.DeepDungeon, player with { Party = [.. player.Party, JobRole.Healer, JobRole.Healer] }));
        Assert.NotNull(QueueRules.FindProblem(duty, EntryMode.DeepDungeon, player with { LeadsParty = false }));
        Assert.NotNull(QueueRules.FindProblem(new DutyInfo(4, 1036, "Sastasha", DutyKind.Dungeon), EntryMode.DeepDungeon, player));
    }

    private static PlanEntry Entry(uint duty, int last) => PlanEntry.Duty(duty, EntryMode.DeepDungeon) with { LastFloor = last };
}
