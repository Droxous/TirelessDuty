using System.Numerics;

namespace TirelessDuty.Core.Tests;

/// <summary>Straight walks, barriers, lifts and jumps that the game does itself, and everything else that once kept a path waiting.</summary>
public class TakenOnTests
{
    private readonly FakeWorld world = new();

    private static PathStep Move(float x, params string[] args) => new(StepKind.Move) { At = new Vector3(x, 0, 0), Args = args };

    private static PathStep Do(StepKind kind, params string[] args) => new(kind) { Args = args };

    private static PathRunner Run(params PathStep[] steps) => new(new PathCursor(new DutyPath(1036, "Test", steps), new RunStyle(false, false, true)));

    private IEnumerable<string> Walks => this.world.Log.Where(x => x.StartsWith("walk") || x.StartsWith("straight"));

    [Fact]
    public void AStraightWalkDoesNotAskTheMap()
    {
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Move(1, PathStep.Straight), Move(2)), 5));
        Assert.Equal(["straight 1", "walk 2"], this.Walks);
    }

    [Fact]
    public void AStraightWalkIsOverAtItsEnd()
    {
        // It ends 20 yalms below its place, which nobody can reach from there.
        this.world.Unreachable.Add(1);
        this.world.Position = new Vector3(0, -20, 0);
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Move(1, PathStep.Straight), Move(2)), 5));
        Assert.Equal(["straight 1", "walk 2"], this.Walks);
    }

    [Fact]
    public void AStraightWalkThatFailsTriesTheMap()
    {
        this.world.Unreachable.Add(50);
        this.world.ReachableFrom = 0.5f;
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Move(50, PathStep.Straight), Move(60)), 15));
        Assert.Equal(["straight 50", "walk 50", "walk 60"], this.Walks);
    }

    [Fact]
    public void ABarrierTakesTheCharacterOn()
    {
        var runner = Run(Move(10), Move(300), Move(310));
        this.world.Walks = WalkState.Walking;
        this.world.Position = new Vector3(8, 0, 0);
        this.world.Play(runner, 1);
        runner.Loads(this.world.Now);
        this.world.Position = new Vector3(295, 0, 0);
        this.world.Play(runner, 0.3);
        Assert.Equal(1, runner.Index);
    }

    [Fact]
    public void ALateBarrierDoesNotSkipTheNextPlace()
    {
        // The step to the barrier was done already when the loading screen came.
        var runner = Run(Move(300), Move(320));
        this.world.Walks = WalkState.Walking;
        this.world.Position = new Vector3(10, 0, 0);
        this.world.Play(runner, 1);
        runner.Loads(this.world.Now);
        this.world.Position = new Vector3(295, 0, 0);
        this.world.Play(runner, 1);
        Assert.Equal(0, runner.Index);
    }

    [Fact]
    public void AForcedJumpTakesTheCharacterOn()
    {
        var runner = Run(Move(10), Move(40));
        this.world.Walks = WalkState.Walking;
        this.world.Position = new Vector3(8, 0, 0);
        this.world.Play(runner, 1);
        this.world.Flags.Add("Jumping61");
        this.world.IsReady = false;
        this.world.Play(runner, 1);
        Assert.Equal(0, runner.Index);
        this.world.Flags.Clear();
        this.world.IsReady = true;
        this.world.Position = new Vector3(35, 0, 0);
        this.world.Play(runner, 0.3);
        Assert.Equal(1, runner.Index);
    }

    [Fact]
    public void ACutsceneSaysNothingAboutTheWay()
    {
        var runner = Run(Move(10), Move(40));
        this.world.Walks = WalkState.Walking;
        this.world.Play(runner, 1);
        this.world.Flags.Add("WatchingCutscene");
        this.world.IsReady = false;
        this.world.Play(runner, 1);
        runner.Loads(this.world.Now);
        this.world.Flags.Clear();
        this.world.IsReady = true;
        this.world.Position = new Vector3(-20, 0, 0);
        this.world.Play(runner, 1);
        Assert.Equal(0, runner.Index);
    }

    [Fact]
    public void AFightThatNeverComesIsNotWaitedForLong()
    {
        var runner = Run(Do(StepKind.WaitFor) with { Until = new CombatCondition() }, Move(2));
        this.world.Play(runner, 9);
        Assert.Equal(0, runner.Index);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void WalksOnWhenNobodyIsLeftToFight()
    {
        var runner = Run(Move(2), Move(3));
        this.world.InCombat = true;
        this.world.Play(runner, 55);
        Assert.Equal(0, runner.Index);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 10));
    }

    [Fact]
    public void FightsBeforeItGoesToAStepForFights()
    {
        var runner = Run(new PathStep(StepKind.Target) { At = new Vector3(5, 0, 0), Args = ["7"] });
        this.world.InCombat = true;
        this.world.Attackers = 2;
        this.world.Play(runner, 2);
        Assert.DoesNotContain("walk 5", this.world.Log);
        this.world.InCombat = false;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 2));
    }

    [Fact]
    public void AnswersTheShortcut()
    {
        var runner = this.Defeated();
        this.world.Play(runner, 3);
        Assert.DoesNotContain("walk 200", this.world.Log);
        // It shows up late, asks, and is gone behind the character.
        this.world.Objects[2000700] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Windows.Add("SelectYesno");
            x.IsReady = false;
        };
        this.world.Play(runner, 1);
        Assert.Contains("answer True", this.world.Log);
        this.world.Objects.Clear();
        this.world.IsReady = true;
        this.world.Play(runner, 0.5);
        Assert.Contains("walk 200", this.world.Log);
    }

    [Fact]
    public void GoesOnWithoutAShortcut()
    {
        var runner = this.Defeated();
        this.world.Play(runner, 6);
        Assert.Contains("walk 200", this.world.Log);
    }

    [Fact]
    public void GoesOnInATalk()
    {
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Windows.Add("Talk");
            x.IsReady = false;
        };
        var runner = Run(Do(StepKind.Interact, "5"), Move(2));
        this.world.Play(runner, 1);
        Assert.Contains("talk", this.world.Log);
        this.world.IsReady = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Theory]
    [InlineData(24u, 50, true)]
    [InlineData(24u, 40, false)]
    [InlineData(33u, 90, false)]
    [InlineData(23u, 53, true)]
    [InlineData(25u, 90, false)]
    public void SomeJobsStepCloserToAGroup(uint job, int level, bool closer) => Assert.Equal(closer, JobGroups.GroupRange(job, level) is not null);

    [Fact]
    public void GoesAfterEnemiesOutOfReachAtOnce()
    {
        var watch = new FightWatch();
        var start = DateTime.UnixEpoch;
        watch.Observe(start, true, false, 100, true);
        Assert.False(watch.Observe(start.AddSeconds(2), true, false, 100, true));
        Assert.True(watch.Observe(start.AddSeconds(4), true, false, 100, true));
    }

    private PathRunner Defeated()
    {
        var runner = Run(Move(100), Do(StepKind.Checkpoint), Move(200), new PathStep(StepKind.KillInRange) { At = new Vector3(300, 0, 0), Args = ["10"] });
        this.world.Enemies = 1;
        this.world.Play(runner, 2);
        this.world.IsDead = true;
        this.world.Play(runner, 5);
        this.world.IsDead = false;
        this.world.Position = default;
        this.world.Log.Clear();
        return runner;
    }
}
