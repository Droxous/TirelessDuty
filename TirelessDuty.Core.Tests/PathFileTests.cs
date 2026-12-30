using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class PathFileTests
{
    private const string Name = "(1036) Sastasha.json";

    private static string Action(string name, string arguments = "", string more = "", string tag = "None") =>
        $$"""{ "Tag": "{{tag}}", "Name": "{{name}}", "Position": { "X": 1.5, "Y": 0.0, "Z": -2.0 }, "Arguments": [{{arguments}}]{{more}} }""";

    private static DutyPath Read(params string[] actions) =>
        AutoDutyPathReader.Read(Name, $$"""{ "Actions": [{{string.Join(",", actions)}}], "Meta": {} }""");

    private static PathStep ReadOne(string action)
    {
        var path = Read(action);
        Assert.Empty(path.Problems);
        return Assert.Single(path.Steps);
    }

    [Fact]
    public void OwnPathsSurviveARoundTrip()
    {
        var path = new DutyPath(1036, "Sastasha", [
            new PathStep(StepKind.Move) { At = new Vector3(1.25f, -3, 0), Note = "Entrance" },
            new PathStep(StepKind.Interact) { Args = ["2000211"], Scope = StepScope.Synced | StepScope.Loot, Until = new NotCondition(new SpawnedCondition(5)) },
            new PathStep(StepKind.Boss) { When = new AllCondition([new JobCondition("Tanks"), new DistanceCondition(new Place(), new Place(new Vector3(1, 2, 3)), Comparison.Less, 5)]) },
        ]);
        var text = PathFile.Write(path);
        var read = PathFile.Read(text);
        Assert.Equal(text, PathFile.Write(read));
        Assert.Equal(path.Steps[0], read.Steps[0] with { Args = path.Steps[0].Args });
        Assert.Equal(StepScope.Synced | StepScope.Loot, read.Steps[1].Scope);
        Assert.Equal(new NotCondition(new SpawnedCondition(5)), read.Steps[1].Until);
        Assert.True(read.IsRunnable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "format": 99, "territory": 1036, "name": "x", "steps": [] }""")]
    [InlineData("""{ "format": 1, "territory": 1036, "name": "x", "steps": [{ "kind": "fly" }] }""")]
    public void OtherFilesAreRefused(string text)
    {
        Assert.Throws<FormatException>(() => PathFile.Read(text));
        Assert.Throws<FormatException>(() => AutoDutyPathReader.Read(Name, text));
    }

    [Theory]
    [InlineData("(1036) Sastasha.json", 1036u, "Sastasha")]
    [InlineData("(1064) 「Tank W2W」 Sohm Al.json", 1064u, "「Tank W2W」 Sohm Al")]
    [InlineData("notes.json", null, null)]
    public void ReadsTheFileName(string file, uint? territory, string? name)
    {
        var read = AutoDutyPathReader.ParseFileName(file);
        Assert.Equal(territory, read?.Territory);
        Assert.Equal(name, read?.Name);
    }

    [Fact]
    public void TranslatesActions()
    {
        var move = ReadOne(Action("MoveTo", "\"\"", tag: "Synced, Treasure"));
        Assert.Equal((StepKind.Move, new Vector3(1.5f, 0, -2), StepScope.Synced | StepScope.Loot), (move.Kind, move.At!.Value, move.Scope));
        Assert.True(ReadOne(Action("StopForCombat", "\"TRUE\"")).IsOn);
        Assert.False(ReadOne(Action("StopForCombat", "\"FALSE\"")).IsOn);
        Assert.Equal(StepKind.Checkpoint, ReadOne(Action("Revival")).Kind);
        Assert.Equal(StepKind.Note, ReadOne(Action("MoveTo", tag: "Comment")).Kind);
        Assert.True(ReadOne(Action("MoveTo", "\"false\"")).IsStraight);
        Assert.False(ReadOne(Action("MoveTo", "\"true\"")).IsStraight);
        Assert.Equal(StepKind.Note, ReadOne(Action("<-- Comment -->")).Kind);
        Assert.Equal(new NotCondition(new FlagCondition("Jumping61")), ReadOne(Action("WaitFor", "\"ConditionFlag;Jumping61;FALSE\"")).Until);
    }

    [Theory]
    [InlineData("\"ObjectData;2005545;IsTargetable;false&ModifyIndex;-1\"")]
    [InlineData("\"ObjectData;2005545;IsTargetable;false\", \"ModifyIndex;-1\"")]
    public void TranslatesConditionActions(string arguments)
    {
        var step = ReadOne(Action("ConditionAction", arguments));
        Assert.Equal(StepKind.GoToStep, step.Kind);
        Assert.Equal("-1", step.Arg(0));
        Assert.Equal(new ObjectCondition(2005545, ObjectProperty.IsTargetable, 0), step.When);
    }

    [Fact]
    public void ReadsPointsInConditions() => Assert.Equal(
        new DistanceCondition(new Place(BaseId: 14619), new Place(new Vector3(26.6f, 17.5f, -78)), Comparison.Less, 3),
        ReadOne(Action("ConditionAction", "\"ObjectDistanceToPoint;14619;<26.6,17.5,-78>;<;3\", \"ModifyIndex;+5\"")).When);

    [Fact]
    public void TranslatesNestedConditions()
    {
        const string conditions = """
            , "Conditions": [{ "$type": "AutoDuty.Data.PathActionConditionNot, AutoDuty", "condition":
            { "$type": "AutoDuty.Data.PathActionConditionJob, AutoDuty", "job": "Tanks" } }]
            """;
        Assert.Equal(new NotCondition(new JobCondition("Tanks")), ReadOne(Action("MoveTo", "", conditions)).When);
    }

    [Fact]
    public void WhatCannotBeDoneIsAProblem()
    {
        const string weather = """, "Conditions": [{ "$type": "AutoDuty.Data.PathActionConditionWeather, AutoDuty", "id": 1 }]""";
        var path = Read(Action("DutySpecificCode", "\"8\""), Action("DutySpecificCode", "\"9\""), Action("MoveTo", "", weather), Action("ChatCommand", "\"/say hi\""));
        Assert.False(path.IsRunnable);
        Assert.Equal(4, path.Steps.Count);
        Assert.Equal(3, path.Problems.Count);
    }
}
