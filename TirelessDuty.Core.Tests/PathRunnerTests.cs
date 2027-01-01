using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class PathRunnerTests
{
    private static readonly RunStyle Synced = new(false, false, true);

    private readonly FakeWorld world = new();

    private static PathStep Move(float x) => new(StepKind.Move) { At = new Vector3(x, 0, 0) };

    private static PathStep At(float x, StepKind kind, params string[] args) => new(kind) { At = new Vector3(x, 0, 0), Args = args };

    private static PathStep Do(StepKind kind, params string[] args) => new(kind) { Args = args };

    private static PathRunner Run(RunStyle style, params PathStep[] steps) => new(new PathCursor(new DutyPath(1036, "Test", steps), style));

    private static PathRunner Run(params PathStep[] steps) => Run(Synced, steps);

    [Fact]
    public void WalksThroughAllSteps()
    {
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Move(1), Do(StepKind.Note), Move(2)), 5));
        Assert.Equal(["walk 1", "walk 2"], this.world.Log.Where(x => x.StartsWith("walk")));
    }

    [Fact]
    public void AStepThatIsBegunIsDoneToTheEnd()
    {
        // The door can't be used a second time, which is what the condition asks for.
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Objects.Remove(5);
            x.IsReady = false;
        };
        var runner = Run(Do(StepKind.Interact, "5") with { When = new ObjectCondition(5, ObjectProperty.IsTargetable, 1) }, Move(2), Move(3));
        this.world.Play(runner, 0.5);
        this.world.IsReady = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.Equal(["walk 2", "walk 3"], this.world.Log.Where(x => x.StartsWith("walk")));
    }

    [Fact]
    public void ACastBeforeADoorIsNotTheDoor()
    {
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.IsReady = false;
        var runner = Run(Do(StepKind.Interact, "5"), Move(2));
        this.world.Play(runner, 1);
        this.world.IsReady = true;
        this.world.Play(runner, 1);
        Assert.Contains("use 5", this.world.Log);
        Assert.DoesNotContain("walk 2", this.world.Log);
    }

    [Fact]
    public void LeavesOutStepsOfOtherRuns()
    {
        var steps = new[]
        {
            Move(1) with { Scope = StepScope.Synced }, Move(2) with { Scope = StepScope.Unsynced },
            Move(3) with { Scope = StepScope.WallToWall }, Move(4) with { Scope = StepScope.Loot },
        };
        this.world.Play(Run(Synced, steps), 5);
        this.world.Play(Run(new RunStyle(true, true, false), steps), 5);
        Assert.Equal(["walk 1", "walk 4", "walk 2", "walk 3"], this.world.Log.Where(x => x.StartsWith("walk")));
    }

    [Fact]
    public void StopsForCombatOnlyWhenTold()
    {
        this.world.InCombat = true;
        var runner = Run(Move(1), Do(StepKind.StopForCombat, "off"), Move(2));
        this.world.Play(runner, 60);
        Assert.Equal(0, runner.Index);

        this.world.InCombat = false;
        this.world.Play(runner, 0.2);
        this.world.InCombat = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void WaitsForTheParty()
    {
        this.world.Walks = WalkState.Walking;
        var runner = Run(Move(1));
        this.world.Play(runner, 1);
        this.world.Play(runner, 1, mayWalk: false);
        Assert.Equal("stop", this.world.Log[^1]);
        this.world.Walks = null;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
    }

    [Fact]
    public void GivesUpWithoutAWay()
    {
        this.world.Walks = WalkState.Failed;
        var runner = Run(Move(1));
        Assert.Equal(RunnerState.Running, this.world.Play(runner, 4));
        Assert.Equal(RunnerState.Stuck, this.world.Play(runner, 20));
        Assert.Contains("no way", runner.Problem);
        Assert.Single(this.world.Log, x => x == "rebuild");
    }

    [Fact]
    public void GoesBackWhenThereIsNoWay()
    {
        var runner = Run(Synced with { ReturnSteps = 5 }, Do(StepKind.Interact, "5"), Move(1), Move(2), Move(3));
        while (runner.Index < 3)
            this.world.Play(runner, 0.1);
        this.world.Walks = WalkState.Failed;
        this.world.Play(runner, 7);
        // Not over the door that was used.
        Assert.Equal(1, runner.Index);
        this.world.Walks = null;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.DoesNotContain("rebuild", this.world.Log);
    }

    [Fact]
    public void NoticesWhenItDoesNotGetAnywhere()
    {
        this.world.Walks = WalkState.Walking;
        var runner = Run(Synced with { StandsStill = TimeSpan.FromSeconds(5) }, Move(1));
        this.world.Play(runner, 4.5);
        Assert.DoesNotContain("stop", this.world.Log);
        this.world.Play(runner, 1);
        Assert.Contains("stop", this.world.Log);
        this.world.Walks = null;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void WaitsWhileTheNavigationLooksForAWay()
    {
        // The Stone Vigil: the navigation waits 12 seconds for a gate, and was stopped after 10.
        this.world.Walks = WalkState.Walking;
        this.world.IsSearching = true;
        var runner = Run(Synced with { StandsStill = TimeSpan.FromSeconds(10) }, Move(1));
        this.world.Play(runner, 60);
        Assert.DoesNotContain("stop", this.world.Log);
        this.world.IsSearching = false;
        this.world.Play(runner, 9);
        Assert.DoesNotContain("stop", this.world.Log);
        this.world.Play(runner, 2);
        Assert.Contains("stop", this.world.Log);
    }

    [Fact]
    public void CountsOnlyTheStepsOfThisRun()
    {
        var other = Move(9) with { Scope = StepScope.Unsynced };
        var runner = Run(Do(StepKind.Note), other, other, Move(1), Do(StepKind.Note), other, Move(2));
        Assert.Equal((1, 2), runner.Progress);
        this.world.Walks = WalkState.Walking;
        this.world.Play(runner, 0.5);
        Assert.Equal((1, 2), runner.Progress);
        this.world.Walks = null;
        this.world.Play(runner, 5);
        Assert.Equal((2, 2), runner.Progress);
    }

    [Fact]
    public void OpensTheCoffersOfABoss()
    {
        this.world.InCombat = this.world.InBossFight = true;
        var runner = Run(At(1, StepKind.Boss), Move(2));
        this.world.Play(runner, 1);
        this.world.InCombat = this.world.InBossFight = false;
        this.world.Coffers = 2;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 10));
        Assert.Equal(0, this.world.Coffers);
    }

    [Fact]
    public void WaitsForTheCofferOfABoss()
    {
        var runner = Run(At(1, StepKind.Boss), Move(2));
        this.Fight(runner);
        this.world.Play(runner, 7);
        Assert.Equal(0, runner.Index);
        this.world.Coffers = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.Equal(0, this.world.Coffers);
    }

    [Fact]
    public void OpensTheCofferOfABossThatCameOnTheWay()
    {
        // It was pulled before the path was there.
        this.world.Walks = WalkState.Walking;
        var runner = Run(Synced with { OnlyBossLoot = true }, Move(1), Move(2));
        this.Fight(runner);
        this.world.Walks = null;
        this.world.Play(runner, 5);
        Assert.Equal(0, runner.Index);
        this.world.Coffers = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.Equal(0, this.world.Coffers);
    }

    [Fact]
    public void OpensTheCofferOfABossThatWasGone()
    {
        this.world.Coffers = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Synced with { OnlyBossLoot = true }, At(1, StepKind.Boss)), 15));
        Assert.Equal(0, this.world.Coffers);
    }

    [Fact]
    public void LeavesCoffersAloneWithoutLoot()
    {
        this.world.Coffers = 1;
        var runner = Run(new RunStyle(false, false, false) { LootWithin = 20 }, At(1, StepKind.Boss), Move(2));
        this.Fight(runner);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.Equal(1, this.world.Coffers);
    }

    [Theory]
    [InlineData(StepKind.Move)]
    [InlineData(StepKind.Boss)]
    [InlineData(StepKind.Interact)]
    public void OpensACofferBesideTheWayToAnything(StepKind kind)
    {
        this.world.Walks = WalkState.Walking;
        this.world.Coffers = 1;
        this.world.Play(Run(Synced with { LootWithin = 20 }, At(1, kind)), 1);
        Assert.Equal(0, this.world.Coffers);
    }

    [Fact]
    public void LeavesACofferThatIsALongWayOff()
    {
        this.world.Coffers = this.world.CoffersFarOff = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Synced with { LootWithin = 20 }, Move(1), Move(2)), 5));
        Assert.Equal(1, this.world.Coffers);
    }

    [Fact]
    public void ACofferWaitsForTheEndOfAFight()
    {
        // The Stone Vigil without level sync doesn't stop for fights between the bosses.
        this.world.InCombat = true;
        this.world.Coffers = 1;
        var runner = Run(Do(StepKind.StopForCombat, "false"), At(1, StepKind.Treasure), Move(2));
        this.world.Play(runner, 60);
        Assert.Equal((1, 1), (runner.Index, this.world.Coffers));
        this.world.InCombat = false;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
        Assert.Equal(0, this.world.Coffers);
        Assert.DoesNotContain("coffer in a fight", this.world.Log);
    }

    private void Fight(PathRunner runner)
    {
        this.world.InCombat = this.world.InBossFight = true;
        this.world.Play(runner, 1);
        this.world.InCombat = this.world.InBossFight = false;
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void CoffersOnTheWayAreAChoice(bool onlyBosses, int left)
    {
        this.world.Coffers = 1;
        this.world.Play(Run(Synced with { LootWithin = 20, OnlyBossLoot = onlyBosses }, Move(1), At(2, StepKind.Treasure) with { Scope = StepScope.Loot }), 5);
        Assert.Equal(left, this.world.Coffers);
    }

    [Fact]
    public void AStepDoesNotTakeForever()
    {
        this.world.Walks = WalkState.Walking;
        Assert.Equal(RunnerState.Stuck, this.world.Play(Run(Move(1)), 400));
    }

    [Fact]
    public void AFightDoesNotCountAsTakingLong()
    {
        this.world.InCombat = true;
        this.world.Attackers = 1;
        Assert.Equal(RunnerState.Running, this.world.Play(Run(Move(1)), 1000));
    }

    [Fact]
    public void ABossIsDoneAfterItsFight()
    {
        this.world.Enemies = 1;
        var runner = Run(At(5, StepKind.Boss), Move(9));
        this.world.Play(runner, 1);
        Assert.Contains("engage", this.world.Log);

        this.world.InCombat = this.world.InBossFight = true;
        this.world.Play(runner, 600);
        Assert.Equal(0, runner.Index);

        this.world.InCombat = this.world.InBossFight = false;
        this.world.Enemies = 0;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 10));
    }

    [Fact]
    public void OtherEnemiesBeforeABossAreNotTheBoss()
    {
        this.world.InCombat = true;
        var runner = Run(At(5, StepKind.Boss));
        this.world.Play(runner, 20);
        this.world.InCombat = false;
        this.world.Enemies = 1;
        this.world.Play(runner, 20);
        Assert.Equal(0, runner.Index);
        Assert.Equal("engage", this.world.Log[^1]);
    }

    [Fact]
    public void ABossThatIsGoneIsSkipped()
    {
        Assert.Equal(RunnerState.Running, this.world.Play(Run(At(5, StepKind.Boss)), 5));
        Assert.Equal(RunnerState.Done, this.world.Play(Run(At(5, StepKind.Boss)), 15));
    }

    [Fact]
    public void UsesAnObjectUntilSomethingHappens()
    {
        this.world.Objects[7] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x => x.IsReady = false;
        var runner = Run(At(1, StepKind.Interact, "7"));
        this.world.Windows.Add("SelectYesno");
        this.world.Play(runner, 2);
        Assert.Contains("answer True", this.world.Log);
        this.world.IsReady = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
    }

    [Fact]
    public void AHitDuringTheCastMeansThatTheDoorIsUsedAgain()
    {
        this.world.Objects[7] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x => x.IsReady = false;
        var runner = Run(At(1, StepKind.Interact, "7"), Move(2));
        this.world.Play(runner, 1);
        this.world.InCombat = this.world.IsReady = true;
        this.world.Play(runner, 5);
        this.world.InCombat = false;
        this.world.OnInteract = x =>
        {
            x.Objects.Clear();
            x.IsReady = false;
        };
        this.world.Play(runner, 1);
        this.world.IsReady = true;
        Assert.Empty(this.world.Objects);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 2));
    }

    [Fact]
    public void ADoorThatOpenedBeforeTheFightIsDone()
    {
        this.world.Objects[7] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x => x.IsReady = false;
        var runner = Run(At(1, StepKind.Interact, "7"), Move(2));
        this.world.Play(runner, 1);
        this.world.Objects.Clear();
        this.world.InCombat = this.world.IsReady = true;
        this.world.Play(runner, 5);
        this.world.InCombat = false;
        this.world.OnInteract = _ => Assert.Fail("The door is open already");
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 2));
    }

    [Fact]
    public void AMissingObjectIsSkipped() =>
        Assert.Equal(RunnerState.Done, this.world.Play(Run(At(1, StepKind.Interact, "7")), 12));

    [Fact]
    public void RepeatsUntilTheConditionHolds()
    {
        var opened = new ObjectCondition(7, ObjectProperty.IsTargetable, 0);
        this.world.Objects[7] = new WorldObject(default, true, 0, 0);
        var runner = Run(Do(StepKind.Wait, "100") with { Until = opened }, Move(3));
        this.world.Play(runner, 5);
        Assert.Equal(0, runner.Index);
        this.world.Objects[7] = new WorldObject(default, false, 0, 0);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 2));
    }

    [Fact]
    public void JumpsCountFromTheStep()
    {
        var spawned = new SpawnedCondition(7);
        this.world.Objects[7] = default;
        var runner = Run(Move(1), Do(StepKind.GoToStep, "-1") with { When = spawned }, Do(StepKind.GoToStep, "+2"), Move(2), Move(3), Do(StepKind.GoToStep, "7"), Move(4), Move(5));
        this.world.Play(runner, 3);
        this.world.Objects.Clear();
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 3));
        Assert.Equal(["walk 1", "walk 3", "walk 5"], this.world.Log.Where(x => x.StartsWith("walk")).Distinct());
    }

    [Fact]
    public void GoesBackToTheCheckpointAfterADeath()
    {
        var runner = Run(Move(100), Do(StepKind.Checkpoint), Move(200), At(300, StepKind.KillInRange, "10"));
        this.world.Enemies = 1;
        this.world.Play(runner, 2);
        Assert.Equal(3, runner.Index);

        this.world.IsDead = true;
        this.world.Play(runner, 5);
        this.world.IsDead = false;
        this.world.Position = default;
        this.world.Objects[2000700] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x => x.Objects.Clear();
        this.world.Log.Clear();
        this.world.Play(runner, 1);
        Assert.Equal(1, runner.Deaths);
        Assert.Equal("use 2000700,2000789", this.world.Log[0]);
        Assert.Contains("walk 200", this.world.Log);
        Assert.DoesNotContain("walk 100", this.world.Log);
    }

    [Fact]
    public void ARaiseOnTheSpotChangesNothing()
    {
        var runner = Run(Move(100), At(300, StepKind.KillInRange, "10"));
        this.world.Enemies = 1;
        this.world.Play(runner, 2);
        this.world.IsDead = true;
        this.world.Play(runner, 5);
        this.world.IsDead = false;
        this.world.Play(runner, 1);
        Assert.Equal(1, runner.Index);
    }

    [Fact]
    public void ARaiseBesideTheBossDoesNotDefeatIt()
    {
        this.world.Enemies = 1;
        var runner = Run(At(5, StepKind.Boss), Move(9));
        this.world.InCombat = this.world.InBossFight = true;
        this.world.Play(runner, 5);
        this.world.IsDead = true;
        this.world.InCombat = this.world.InBossFight = false;
        this.world.Play(runner, 5);
        this.world.IsDead = false;
        this.world.Position = new Vector3(20, 0, 0);
        this.world.Log.Clear();
        this.world.Play(runner, 30);
        Assert.Equal(0, runner.Index);
        Assert.Equal("engage", this.world.Log[^1]);
    }

    [Theory]
    [InlineData(StepKind.Move)]
    [InlineData(StepKind.Boss)]
    [InlineData(StepKind.Interact, "5")]
    [InlineData(StepKind.Treasure)]
    [InlineData(StepKind.KillInRange, "10")]
    [InlineData(StepKind.Wait, "100")]
    public void AFightWithNobodyLeftDoesNotLastForever(StepKind kind, params string[] args)
    {
        this.world.InCombat = true;
        Assert.Equal(RunnerState.Done, this.world.Play(Run(At(3, kind, args), Move(9)), 400));
    }

    [Fact]
    public void ABossThatIsOutOfReachIsNotDefeated()
    {
        this.world.InCombat = this.world.InBossFight = true;
        var runner = Run(At(5, StepKind.Boss), Move(9));
        this.world.Play(runner, 5);
        this.world.InBossFight = false;
        this.world.Play(runner, 120);
        Assert.Equal(0, runner.Index);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void ADoorThatStayedClosedIsUsedAgain(bool canBeUsed, int uses)
    {
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.Unreachable.Add(3);
        var runner = Run(Synced with { ReturnSteps = 3 }, At(1, StepKind.Interact, "5"), Move(2), Move(3));
        this.world.Play(runner, 21);
        if (canBeUsed)
            this.world.OnInteract = x => x.Unreachable.Clear();
        else
            this.world.Objects.Remove(5);
        this.world.Play(runner, 60);
        Assert.Equal(uses, this.world.Log.Count(x => x == "use 5"));
        Assert.Equal(canBeUsed, runner.Problem is null);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(5, 4)]
    [InlineData(6, 4)]
    [InlineData(7, 7)]
    [InlineData(8, 7)]
    public void TheLaterOfBossAndCheckpointCounts(int at, int expected)
    {
        var cursor = new PathCursor(new DutyPath(1, "", [Move(1), At(2, StepKind.Boss), Move(3), Move(4), Do(StepKind.Checkpoint), Move(5), At(6, StepKind.Boss), Move(7), Move(8)]), Synced);
        cursor.Jump(at.ToString());
        cursor.ReturnFromDeath();
        Assert.Equal(expected, cursor.Index);
    }

    [Fact]
    public void StartsInTheMiddle()
    {
        var runner = Run(Do(StepKind.StopForCombat, "off"), Move(10), Move(20), Move(30));
        runner.StartNear(new Vector3(21, 0, 0));
        Assert.Equal(2, runner.Index);
        this.world.InCombat = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 3));
    }

    [Fact]
    public void LetsGoOfTheKeyAfterWalkingForward()
    {
        this.world.Play(Run(Do(StepKind.WalkForward, "1000")), 3);
        Assert.Equal(["forward True", "forward False"], this.world.Log.Where(x => x.StartsWith("forward")));
    }

    [Theory]
    [InlineData("/rotation off", true)]
    [InlineData("/say hello", false)]
    [InlineData("/xldisableplugin Dalamud", false)]
    [InlineData("/rotation off\n/say hello", false)]
    [InlineData(null, false)]
    public void OnlySendsHarmlessCommands(string? command, bool allowed)
    {
        Assert.Equal(allowed, PathCommands.IsAllowed(command));
        this.world.Play(Run(Do(StepKind.Command, command ?? "")), 1);
        Assert.Equal(allowed, this.world.Log.Contains(command!));
    }
}
