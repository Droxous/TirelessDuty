using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class PathEditTests
{
    private static PathStep Named(string name) => new(StepKind.Move) { Note = name };

    private static PathStep Jump(string to) => new(StepKind.GoToStep) { Args = [to] };

    private static PathEdit Edit(params PathStep[] steps) => new(new DutyPath(1036, "Test", steps));

    /// <summary>The step that a jump leads to.</summary>
    private static string Goal(PathEdit edit)
    {
        var at = edit.Steps.ToList().FindIndex(x => x.Kind == StepKind.GoToStep);
        var text = edit.Steps[at].Args[0];
        var goal = text[0] is '+' or '-' ? at + int.Parse(text) : int.Parse(text);
        return goal == edit.Steps.Count ? "end" : edit.Steps[goal].Note;
    }

    [Theory]
    [InlineData("-2")]
    [InlineData("1")]
    public void JumpsKeepTheirGoal(string jump)
    {
        var edit = Edit(Named("a"), Named("b"), Named("c"), Jump(jump), Named("d"));
        Assert.Equal("b", Goal(edit));
        edit.Insert(2, Named("new"));
        Assert.Equal("b", Goal(edit));
        edit.Insert(0, Named("first"));
        Assert.Equal("b", Goal(edit));
        edit.Move(2, 5);
        Assert.Equal("b", Goal(edit));
        edit.Move(4, 0);
        Assert.Equal("b", Goal(edit));
        edit.Remove(edit.Steps.ToList().FindIndex(x => x.Note == "a"));
        Assert.Equal("b", Goal(edit));
    }

    [Fact]
    public void WithoutItsGoalAJumpLeadsToTheNextStep()
    {
        var edit = Edit(Named("a"), Jump("+1"), Named("b"), Named("c"));
        edit.Remove(2);
        Assert.Equal("c", Goal(edit));
        edit.Remove(2);
        Assert.Equal("end", Goal(edit));
    }

    [Fact]
    public void OnlyRealChangesCount()
    {
        var edit = Edit(Named("a"), Named("b"));
        edit.Move(1, 1);
        edit.Remove(7);
        edit.Rename("Test");
        Assert.False(edit.IsChanged);
        edit.Replace(0, Named("a") with { At = Vector3.One });
        Assert.True(edit.IsChanged);
        Assert.Equal(Vector3.One, edit.Finish().Steps[0].At);
    }

    [Fact]
    public void AStepCanBeWrittenAsText()
    {
        var step = new PathStep(StepKind.Interact) { At = new Vector3(1, 2, 3), Args = ["5"], When = new ItemCondition(7, Comparison.GreaterOrEqual, 2) };
        var read = PathFile.ReadStep(PathFile.WriteStep(step));
        Assert.Equal(step.When, read.When);
        Assert.Equal((step.Kind, step.At, "5"), (read.Kind, read.At, read.Args[0]));
        Assert.Throws<FormatException>(() => PathFile.ReadStep("{ \"kind\": \"nonsense\" }"));
    }
}
