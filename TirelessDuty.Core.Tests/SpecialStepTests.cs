using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class SpecialStepTests
{
    private readonly FakeWorld world = new();

    [Fact]
    public void TheCoralOfSastashaIsRemembered()
    {
        var path = Read(1036, Action("DutySpecificCode", "1"), Action("DutySpecificCode", "2"), Action("DutySpecificCode", "3"));
        Assert.True(path.IsRunnable);
        this.world.Objects[2001548] = new WorldObject(default, true, 0, 0);
        this.world.Objects[2000214] = new WorldObject(default, true, 0, 0);
        this.world.Objects[2000216] = new WorldObject(default, true, 0, 0);
        this.world.OnInteract = x =>
        {
            x.Objects.Remove(x.Log[^1] == "use 2000214" ? 2000214u : 2000216u);
            x.IsReady = false;
        };
        var runner = new PathRunner(new PathCursor(path, new RunStyle(false, false, false)));
        this.world.Play(runner, 1);
        this.world.IsReady = true;
        this.world.Play(runner, 1);
        Assert.Contains("use 2000214", this.world.Log);
        Assert.Contains("use 2000216", this.world.Log);
    }

    [Fact]
    public void AVoteOnlyMakesTheStepsOfItsWayCount()
    {
        const string route = """, "Conditions": [{ "$type": "AutoDuty.Data.PathActionConditionVariantPath, AutoDuty", "pathIndices": [{0}] }]""";
        var path = Read(1315, Action("VariantVote", "2", route.Replace("{0}", "9, 10")), Action("ChatCommand", "/bow", route.Replace("{0}", "3")),
            Action("ChatCommand", "/s I am returned!", route.Replace("{0}", "10")));
        this.world.Route = 10;
        this.world.Votes = true;
        Assert.Equal(RunnerState.Done, this.Play(path));
        Assert.Equal(["vote 2", "/s I am returned!"], this.world.Log.Where(x => x != "stop"));
    }

    [Theory]
    [InlineData("/s I am returned!", true)]
    [InlineData("/s I am returned! ", true)]
    [InlineData("/s I am returned! Buy gil", false)]
    [InlineData("/s hello", false)]
    [InlineData("/sh I am returned!", false)]
    public void NothingElseIsEverSaid(string command, bool allowed) => Assert.Equal(allowed, PathCommands.IsAllowed(command));

    [Fact]
    public void JumpsOnTheWay()
    {
        this.world.Walks = WalkState.Walking;
        var runner = new PathRunner(new PathCursor(Read(1142, Action("JumpTo", "1.5, 2, -3", "500")), new RunStyle(false, false, false)));
        this.world.Play(runner, 0.4);
        Assert.DoesNotContain("jump", this.world.Log);
        this.world.Play(runner, 0.4);
        Assert.Contains("jump", this.world.Log);
        this.world.Walks = WalkState.Arrived;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 1));
        Assert.Equal("straight 1.5", this.world.Log[0]);
    }

    [Fact]
    public void GoesBackUntilTheFriendsAreHealed()
    {
        this.world.Friends[19149] = 0.5f;
        var runner = new PathRunner(new PathCursor(Read(1315, Action("ChatCommand", "/ac Cure"), Action("DutySpecificCode", "1")), new RunStyle(false, false, false)));
        this.world.Play(runner, 3);
        Assert.True(this.world.Log.Count(x => x == "/ac Cure") > 2);
        this.world.Friends[19149] = 1;
        Assert.Equal(RunnerState.Done, this.world.Play(runner, 3));
    }

    [Fact]
    public void ActionsWaitUntilTheyCanBeUsed()
    {
        this.world.Actions[7559] = 580;
        var path = Read(1044, Action("Action", "Action\", \"7559"));
        var runner = new PathRunner(new PathCursor(path, new RunStyle(false, false, false)));
        this.world.Play(runner, 2);
        Assert.Empty(this.world.Log);
        this.world.Actions[7559] = 0;
        this.world.Play(runner, 1);
        Assert.Contains("action Action 7559", this.world.Log);
    }

    [Fact]
    public void WallsObjectivesAndActionsAreConditions()
    {
        this.world.Walls.Add(17944936338948096);
        this.world.Objectives.Add(1);
        this.world.Actions[5] = 573;
        Assert.False(new NotCondition(new BlockedCondition("CollisionBox", 17944936338948096)).Holds(this.world));
        Assert.True(new ObjectiveCondition(0, Comparison.GreaterOrEqual, 1).Holds(this.world));
        Assert.False(new ObjectiveCondition(1, Comparison.Less, 1).Holds(this.world));
        Assert.True(new ActionCondition("Action", 5, 573).Holds(this.world));
    }

    [Fact]
    public void AnUnknownSpecialStepStaysAProblem() => Assert.False(Read(1036, Action("DutySpecificCode", "9")).IsRunnable);

    private RunnerState Play(DutyPath path) => this.world.Play(new PathRunner(new PathCursor(path, new RunStyle(false, false, false))), 60);

    private static string Action(string name, string argument, string more = "") =>
        $$"""{ "Name": "{{name}}", "Position": { "X": 0, "Y": 0, "Z": 0 }, "Arguments": ["{{argument}}"{{(more.StartsWith(',') || more.Length == 0 ? "" : $", \"{more}\"")}}]{{(more.StartsWith(',') ? more : "")}} }""";

    private static DutyPath Read(uint territory, params string[] actions) =>
        PathFile.Read(PathFile.Write(AutoDutyPathReader.Read($"({territory}) Test.json", $$"""{ "Actions": [{{string.Join(", ", actions)}}] }""")));
}
