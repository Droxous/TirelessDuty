using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class MemoryTests
{
    private static readonly RunStyle Style = new(false, false, true) { ReturnSteps = 1 };

    private readonly FakeWorld world = new();

    private static DutyPath Path(params PathStep[] steps) => new(1036, "Test", steps);

    private static PathStep Move(float x) => new(StepKind.Move) { At = new Vector3(x, 0, 0) };

    private static PathRunner Run(DutyPath path, PathNotes notes) => new(new PathCursor(path, Style), null, notes);

    [Fact]
    public void GoesPastAPlaceThatCannotBeReachedAndRemembersIt()
    {
        var notes = new PathNotes();
        var path = Path(Move(1), Move(2), Move(3));
        this.world.Unreachable.Add(2);
        var runner = Run(path, notes);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 120));
        Assert.Equal(Detour.Skip, notes.Find(path, 1)!.Works);
        Assert.True(runner.TimesStuck > 0);

        // The next time it doesn't even try.
        this.world.Log.Clear();
        Assert.Equal(RunnerState.Done, this.world.Play(Run(path, notes), 5));
        Assert.DoesNotContain("walk 2", this.world.Log);
    }

    [Fact]
    public void NearIsTriedBeforeItIsLeftOut()
    {
        var notes = new PathNotes();
        var path = Path(Move(1), Move(2), Move(3));
        this.world.Unreachable.Add(2);
        this.world.ReachableFrom = 5;
        Assert.Equal(RunnerState.Done, this.world.Play(Run(path, notes), 120));
        Assert.Equal(Detour.Near, notes.Find(path, 1)!.Works);
    }

    [Fact]
    public void ALostDoorIsNotRememberedAndNothingGoesOnForever()
    {
        var notes = new PathNotes();
        this.world.Unreachable.Add(2);
        var path = Path(Move(1), new PathStep(StepKind.Interact) { At = new Vector3(2, 0, 0), Args = ["5"] }, Move(3));
        // What comes behind it can be reached all the same. The next run tries the door again.
        Assert.Equal(RunnerState.Done, this.world.Play(Run(path, notes), 300));
        Assert.DoesNotContain(notes.Steps.Values, x => x.Works != Detour.None);

        this.world.Unreachable.UnionWith([1, 2, 3, 4, 5, 6, 7, 8]);
        Assert.Equal(RunnerState.Stuck, this.world.Play(Run(Path([.. Enumerable.Range(1, 8).Select(x => Move(x))]), notes), 1200));
        Assert.DoesNotContain(notes.Steps.Values, x => x.Works != Detour.None);
    }

    [Fact]
    public void APlaceThatIsNotNeededIsRemembered()
    {
        var notes = new PathNotes();
        this.world.Unreachable.Add(2);
        var path = Path(Move(1), new PathStep(StepKind.KillInRange) { At = new Vector3(2, 0, 0), Args = ["10"] }, Move(3));
        Assert.Equal(RunnerState.Done, this.world.Play(Run(path, notes), 120));
        Assert.Equal(Detour.Here, notes.Find(path, 1)!.Works);

        // The next time it only tries the way, without a new map.
        this.world.Log.Clear();
        Assert.Equal(RunnerState.Done, this.world.Play(Run(path, notes), 15));
        Assert.Contains("walk 2", this.world.Log);
        Assert.DoesNotContain("rebuild", this.world.Log);
    }

    [Fact]
    public void RestsBeforeAPlaceThatWasTooDangerous()
    {
        var path = Path(Move(1), Move(2));
        var notes = new PathNotes();
        notes.Died(path, 1);
        Assert.False(notes.IsDangerous);
        notes.Died(path, 1);
        Assert.True(notes.IsDangerous);
        this.world.Health = 0.5f;
        var runner = Run(path, notes);
        this.world.Play(runner, 5);
        Assert.Equal(1, runner.Index);
        this.world.Health = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
        notes.Finish(true);
        Assert.False(notes.IsDangerous);
    }

    [Fact]
    public void AnotherPathIsBetterAfterTwoFailures()
    {
        var notes = new PathNotes();
        notes.Finish(false);
        Assert.False(notes.IsHopeless);
        notes.Finish(false);
        Assert.True(notes.IsHopeless);
        notes.Finish(true);
        Assert.False(notes.IsHopeless);
    }

    [Fact]
    public void LearnsFromDefeatsUntilTheDutyIsWon()
    {
        var memory = new Memory();
        Assert.Equal(Care.None, memory.CareIn(5));
        memory.Defeated(5, 77, "Boss", "", default);
        Assert.Equal(Care.WaitForActions, memory.CareIn(5));
        memory.Defeated(5, 77, "Boss", "Stood in it", default);
        Assert.True(memory.CareIn(5).HasFlag(Care.Eat | Care.WearBetterGear | Care.SmallPulls));
        Assert.Equal(Care.None, memory.CareIn(6));
        memory.Won(5);
        Assert.Equal(Care.None, memory.CareIn(5));
        Assert.Equal(2, memory.Enemies[5][77].Total);
    }

    [Fact]
    public void SurvivesTheFile()
    {
        var file = System.IO.Path.GetTempFileName();
        try
        {
            var path = Path(Move(1));
            var memory = new Memory();
            memory.PathNotes("a").Worked(path, 0, Detour.Near);
            memory.Defeated(5, 77, "Boss", "Why", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            memory.Found(5, 100, 1);
            memory.Found(6, 100, 3);
            memory.Write(file);
            var read = Memory.Read(file);
            Assert.Equal(Detour.Near, read.PathNotes("a").Find(path, 0)!.Works);
            Assert.Equal("Why", read.Enemies[5][77].Reason);
            Assert.Equal([6u, 5u], read.SourcesOf(100));
            File.WriteAllText(file, "{ broken");
            Assert.Empty(Memory.Read(file).Paths);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TheReportSaysWhatFailed()
    {
        var test = new TestResult("Sastasha", Milestones.Queued | Milestones.Entered, 2, 1, TimeSpan.FromMinutes(4), "Stopped");
        Assert.False(test.IsGood);
        var text = CheckReport.Write("1.0", [new Check("Boss Mod", CheckResult.Warning, "Missing")], test, [new LogLine(default, "Entered", false)]);
        Assert.Contains("[warn] Boss Mod: Missing", text);
        Assert.Contains("[ok]   Entrance", text);
        Assert.Contains("[FAIL] Walking", text);
        Assert.Contains("FAILED", text);
        Assert.True((test with { Reached = (Milestones)127 }).IsGood);
    }

    [Fact]
    public void ATestRunIsEasy()
    {
        DutyInfo[] duties = [Dungeon(1, 15), Dungeon(2, 50), Dungeon(3, 85), Dungeon(4, 60) with { HasSupport = false }];
        Assert.Equal(2u, TestRun.Choose(duties, 90, 999, _ => true)!.Id);
        Assert.Equal(1u, TestRun.Choose(duties, 16, 999, _ => true)!.Id);
        Assert.Null(TestRun.Choose(duties, 90, 999, _ => false));
    }

    private static DutyInfo Dungeon(uint id, int level) => new(id, id, "", DutyKind.Dungeon) { RequiredLevel = level, HasSupport = true };
}
