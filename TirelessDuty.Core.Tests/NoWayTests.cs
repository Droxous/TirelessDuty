using System.Numerics;

namespace TirelessDuty.Core.Tests;

/// <summary>A run goes on as long as anything can still be reached.</summary>
public class NoWayTests
{
    private static readonly RunStyle Style = new(false, false, true);

    private readonly FakeWorld world = new();

    private static PathStep Move(float x) => At(x, StepKind.Move);

    private static PathStep At(float x, StepKind kind, params string[] args) => new(kind) { At = new Vector3(x, 0, 0), Args = args };

    private static PathStep Do(StepKind kind, params string[] args) => new(kind) { Args = args };

    private static PathRunner Run(params PathStep[] steps) => new(new PathCursor(new DutyPath(1036, "Test", steps), Style));

    [Theory]
    [InlineData(StepKind.KillInRange, "15")]
    [InlineData(StepKind.StopForCombat, "on")]
    [InlineData(StepKind.Wait, "100")]
    [InlineData(StepKind.WaitFor)]
    [InlineData(StepKind.WalkForward, "100")]
    [InlineData(StepKind.Interact, "5")]
    [InlineData(StepKind.Boss)]
    [InlineData(StepKind.Treasure)]
    public void APlaceOutOfReach_DoesNotEndTheRun(StepKind kind, params string[] args)
    {
        this.world.Unreachable.Add(2);
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Move(1), At(2, kind, args), Move(3)), 200));
        Assert.Contains("walk 3", this.world.Log);
    }

    [Fact]
    public void ASettingOutOfReach_TakesNoNewMap()
    {
        this.world.Unreachable.Add(2);
        Assert.Equal(RunnerState.Done, this.world.Play(Run(At(2, StepKind.StopForCombat, "on"), Move(3)), 12));
        Assert.DoesNotContain("rebuild", this.world.Log);
    }

    [Fact]
    public void ADoorOutOfReach_IsUsedWhenItIsInSight()
    {
        this.world.Unreachable.Add(2);
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Objects.Clear();
            x.IsReady = false;
        };
        var runner = Run(At(2, StepKind.Interact, "5"), Move(3));
        this.world.Play(runner, 60);
        Assert.Contains("use 5", this.world.Log);
        this.world.IsReady = true;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void AClosedDoor_NamesTheFirstStep()
    {
        this.world.Unreachable.UnionWith([2, 3, 4, 5, 6, 7, 8]);
        var runner = Run([Move(1), At(2, StepKind.Interact, "5"), .. Enumerable.Range(3, 6).Select(x => Move(x))]);
        Assert.Equal(RunnerState.Stuck, this.world.Play(runner, 1200));
        Assert.Equal("There is no way to step 1.", runner.Problem);
    }

    [Fact]
    public void EnemiesOutOfReach_AreLeftBehind()
    {
        this.world.Enemies = 2;
        var runner = Run(At(1, StepKind.KillInRange, "15"), Move(2));
        this.world.Play(runner, 100);
        Assert.Equal(0, runner.Index);
        // The time of a fight doesn't count.
        this.world.InCombat = true;
        this.world.Attackers = 1;
        this.world.Play(runner, 200);
        this.world.InCombat = false;
        this.world.Play(runner, 100);
        Assert.Equal(0, runner.Index);
        Assert.Equal(new Vector3(1, 0, 0), this.world.EngagedAround);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 30));
    }

    [Theory]
    [InlineData(StepKind.Move)]
    [InlineData(StepKind.Wait, "100")]
    public void AStepThatTakesTooLong_IsLeftOut(StepKind kind, params string[] args)
    {
        this.world.Walks = WalkState.Walking;
        var runner = Run(At(1, kind, args), Move(2));
        this.world.Play(runner, 301);
        this.world.Walks = null;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void ALongCutscene_DoesNotCount()
    {
        this.world.IsReady = false;
        this.world.Flags.Add("WatchingCutscene");
        var runner = Run(Move(1), Move(2));
        this.world.Play(runner, 900);
        Assert.Equal(0, runner.Index);
    }

    [Fact]
    public void GoingBackForEver_Ends()
    {
        var runner = Run(Do(StepKind.Wait, "500"), Do(StepKind.GoToStep, "-1") with { When = new ItemCondition(7, Comparison.Less, 1) }, Move(3));
        this.world.Play(runner, 290);
        Assert.DoesNotContain("walk 3", this.world.Log);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 20));
    }

    [Fact]
    public void GoingBack_StartsOverForTheNextTime()
    {
        this.world.InCombat = true;
        this.world.Attackers = 1;
        var runner = Run(Do(StepKind.StopForCombat, "off"), Do(StepKind.Rotation, "on"), Do(StepKind.GoToStep, "-1") with { When = new CombatCondition() }, Move(3));
        this.world.Play(runner, 1000);
        Assert.DoesNotContain("walk 3", this.world.Log);
        this.world.InCombat = false;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void AGrowingMap_IsWaitedFor()
    {
        this.world.Unreachable.Add(2);
        this.world.IsMapGrowing = true;
        var runner = Run(Move(1), Move(2), Move(3));
        this.world.Play(runner, 500);
        Assert.Equal((1, true), (runner.Index, runner.WaitsForMap));
        Assert.DoesNotContain("rebuild", this.world.Log);
        this.world.IsMapGrowing = false;
        this.world.Unreachable.Clear();
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
        Assert.False(runner.WaitsForMap);
    }

    [Fact]
    public void AMapThatStopsGrowing_IsNotWaitedFor()
    {
        var start = DateTime.UnixEpoch;
        var growth = new MapGrowth();
        growth.Observe(start, true, 0.1f);
        Assert.True(growth.IsWorthIt);
        growth.Observe(start + MapGrowth.Stall, true, 0.1f);
        Assert.False(growth.IsWorthIt);
        growth.Observe(start + MapGrowth.Stall, true, 0.2f);
        Assert.True(growth.IsWorthIt);
        growth.Observe(start + MapGrowth.Limit, true, 0.3f);
        Assert.False(growth.IsWorthIt);
        growth.Observe(start + MapGrowth.Limit, false, 1);
        growth.Observe(start + MapGrowth.Limit, true, 0);
        Assert.True(growth.IsWorthIt);
    }

    [Fact]
    public void AJump_RunsToTheEdgeFirst()
    {
        var runner = Run(At(1, StepKind.Jump, "300"), Move(2));
        this.world.Play(runner, 0.3);
        Assert.DoesNotContain("jump", this.world.Log);
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 3));
        Assert.Equal(["walk 1", "forward True", "jump", "forward False", "walk 2"], this.world.Log.Where(x => x != "stop"));
    }

    [Fact]
    public void AJumpWithoutARun_StaysInPlace()
    {
        Assert.Equal(RunnerState.Done, this.world.Play(Run(Do(StepKind.Jump)), 3));
        Assert.Single(this.world.Log, x => x == "jump");
        Assert.DoesNotContain("forward True", this.world.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WalkingForward_EndsWhenTheGameTakesOver(bool byLoading)
    {
        var runner = Run(Do(StepKind.WalkForward, "9000"), Move(2));
        this.world.Play(runner, 2);
        if (byLoading)
            this.world.IsReady = false;
        else
            this.world.Flags.Add("Jumping61");
        this.world.Play(runner, 1);
        Assert.Contains("forward False", this.world.Log);
        Assert.Equal(0, runner.Index);
        this.world.IsReady = true;
        this.world.Flags.Clear();
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
    }

    [Fact]
    public void AnObjectThatComesLate_IsUsed()
    {
        var runner = Run(Do(StepKind.Interact, "5"));
        this.world.Play(runner, 8);
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.Play(runner, 1);
        Assert.Contains("use 5", this.world.Log);
    }

    [Fact]
    public void ACastOnTheWayToADoor_IsNotTheDoor()
    {
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.HasUsed = false;
        var runner = Run(Do(StepKind.Interact, "5"), Move(2));
        this.world.Play(runner, 1);
        this.world.IsReady = false;
        this.world.Play(runner, 1);
        this.world.IsReady = true;
        this.world.Play(runner, 5);
        Assert.Equal(0, runner.Index);
    }

    [Theory]
    [InlineData(2000005u, 2)]
    [InlineData(1000005u, 1)]
    public void ACastThatWasBrokenOff_IsTriedOnceMore(uint id, int uses)
    {
        this.world.Objects[id] = new WorldObject(default, true, 0, 0);
        var count = 0;
        this.world.OnInteract = x =>
        {
            count++;
            x.IsReady = false;
        };
        var runner = Run(Do(StepKind.Interact, id.ToString()), Move(2));
        for (var i = 0; i < 20; i++)
        {
            this.world.Play(runner, 0.5);
            this.world.IsReady = true;
        }

        Assert.Equal(uses, count);
        Assert.Contains("walk 2", this.world.Log);
    }

    [Fact]
    public void TheOtherLever_StaysAsItIs()
    {
        this.world.Objects[2000005] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Objects.Remove(2000005);
            x.Objects[2000006] = new WorldObject(default, true, 0, 0);
            x.IsReady = false;
        };
        var runner = Run(Do(StepKind.Interact, "2000005", "2000006"), Move(2));
        this.world.Play(runner, 1);
        this.world.IsReady = true;
        this.world.Play(runner, 5);
        Assert.Contains("walk 2", this.world.Log);
        Assert.False(this.world.Objects.ContainsKey(2000005));
        Assert.Single(this.world.Log, x => x.StartsWith("use"));
    }

    [Fact]
    public void ABossOutOfReach_GetsAnotherWalkAfterADeath()
    {
        this.world.Unreachable.Add(5);
        this.world.Position = new Vector3(100, 0, 0);
        this.world.Enemies = 1;
        var runner = Run(At(5, StepKind.Boss), Move(9));
        this.world.Play(runner, 60);
        Assert.Equal("engage", this.world.Log[^1]);

        this.world.IsDead = true;
        this.world.Play(runner, 1);
        this.world.IsDead = false;
        this.world.Position = default;
        this.world.Unreachable.Clear();
        this.world.Log.Clear();
        this.world.Play(runner, 10);
        Assert.Contains("walk 5", this.world.Log);
        Assert.Equal(0, runner.Index);
    }

    [Fact]
    public void ALongSearchForADoor_EndsWithUsingIt()
    {
        this.world.Objects[5] = new WorldObject(default, true, 0, 0);
        this.world.Walks = WalkState.Walking;
        this.world.IsSearching = true;
        var runner = Run(At(2, StepKind.Interact, "5"), Move(3));
        this.world.Play(runner, 290);
        Assert.DoesNotContain("use 5", this.world.Log);
        this.world.Play(runner, 20);
        Assert.Contains("use 5", this.world.Log);
    }

    [Fact]
    public void AStrongEnemyFarFromTheBoss_IsNotTheBoss()
    {
        this.world.Walks = WalkState.Walking;
        var runner = Run(At(200, StepKind.Boss), Move(300));
        this.world.Play(runner, 1);
        this.world.InCombat = this.world.InBossFight = true;
        this.world.Play(runner, 5);
        this.world.InCombat = this.world.InBossFight = false;
        this.world.Play(runner, 30);
        Assert.Equal(0, runner.Index);
        Assert.Equal("walk 200", this.world.Log[^1]);
    }

    [Fact]
    public void ABossThatLeftTheFight_IsFoughtAgain()
    {
        this.world.Enemies = 1;
        var runner = Run(At(5, StepKind.Boss), Move(9));
        this.world.InCombat = this.world.InBossFight = true;
        this.world.Play(runner, 5);
        this.world.InCombat = this.world.InBossFight = false;
        this.world.IsBossBack = true;
        this.world.Play(runner, 30);
        Assert.Equal(0, runner.Index);
        this.world.InCombat = this.world.InBossFight = true;
        this.world.IsBossBack = false;
        this.world.Play(runner, 5);
        this.world.InCombat = this.world.InBossFight = false;
        this.world.Enemies = 0;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 15));
    }

    [Fact]
    public void StopsForFights_AfterADefeat()
    {
        var runner = Run(Do(StepKind.StopForCombat, "off"), Move(1), Do(StepKind.Wait, "60000"));
        this.world.Play(runner, 2);
        Assert.True(runner.IgnoresFights);
        this.world.IsDead = true;
        this.world.Play(runner, 1);
        Assert.False(runner.IgnoresFights);
    }

    [Fact]
    public void StopsForFights_AfterABoss()
    {
        this.world.Enemies = 1;
        var runner = Run(Do(StepKind.StopForCombat, "off"), At(5, StepKind.Boss));
        this.world.Play(runner, 2);
        Assert.False(runner.IgnoresFights);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void SpawnedOrNot_IsRead(string wanted, bool holds)
    {
        var path = Read("ConditionAction", $"ObjectSpawned;7;{wanted}&ModifyIndex;-1");
        this.world.Objects[7] = default;
        Assert.Equal(holds, path.Steps[0].When!.Holds(this.world));
    }

    [Fact]
    public void ABossThatShowsUpLate_IsWaitedForAtThePlace()
    {
        // Ihuykatumu: back to the place before as long as the boss isn't there. It is only seen from the place of the step.
        var runner = Run(At(1, StepKind.Wait, "500"), At(2, StepKind.GoToStep, "-1") with { When = new NotCondition(new SpawnedCondition(7)) }, Move(3));
        this.world.Play(runner, 10);
        Assert.DoesNotContain("walk 3", this.world.Log);
        this.world.Objects[7] = default;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 5));
    }

    [Fact]
    public void TheCofferOfABoss_IsRead() =>
        Assert.Equal(new Vector3(18.52f, -9.42f, -42.97f), PathStep.ParsePoint(Read("Boss", "<18.52, -9.42, -42.97>").Steps[0].Arg(0)));

    private static DutyPath Read(string name, string argument) =>
        AutoDutyPathReader.Read("(1167) Test.json", $$"""{ "Actions": [{ "Name": "{{name}}", "Position": { "X": 0, "Y": 0, "Z": 0 }, "Arguments": ["{{argument}}"] }] }""");
}
