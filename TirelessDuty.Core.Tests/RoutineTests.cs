namespace TirelessDuty.Core.Tests;

public class RoutineTests
{
    private readonly List<string> log = [];
    private DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void WaitsBetweenSteps()
    {
        var routine = new Routine(this.Two());
        Assert.False(routine.Update(this.now));
        Assert.Equal(["one"], this.log);
        Assert.False(this.After(routine, 0.9));
        Assert.True(this.After(routine, 0.2));
        Assert.Equal(["one", "two"], this.log);
        Assert.Null(routine.Problem);
    }

    [Fact]
    public void GoesOnAsSoonAsTheConditionHolds()
    {
        var open = false;
        var routine = new Routine(this.Wait(() => open, null));
        Assert.False(routine.Update(this.now));
        open = true;
        Assert.True(this.After(routine, 0.1));
        Assert.Equal(["after"], this.log);
    }

    [Fact]
    public void GoesOnWithoutTheConditionWhenNoProblemIsGiven()
    {
        var routine = new Routine(this.Wait(() => false, null));
        Assert.False(routine.Update(this.now));
        Assert.True(this.After(routine, 5));
        Assert.Equal(["after"], this.log);
    }

    [Fact]
    public void EndsWithTheProblemWhenTimeIsUp()
    {
        var routine = new Routine(this.Wait(() => false, "It didn't open."));
        Assert.False(routine.Update(this.now));
        Assert.True(this.After(routine, 5));
        Assert.Equal("It didn't open.", routine.Problem);
        Assert.Empty(this.log);
    }

    [Fact]
    public void StepsInsideStepsRunInOrder()
    {
        var routine = new Routine(this.Nested());
        Assert.False(routine.Update(this.now));
        Assert.True(this.After(routine, 1));
        Assert.Equal(["start", "one", "two", "end"], this.log);
    }

    [Fact]
    public void CleansUpEverythingWhenStopped()
    {
        var routine = new Routine(this.Guarded(this.Guarded(this.Wait(() => false, null))));
        routine.Update(this.now);
        routine.Dispose();
        Assert.True(routine.IsDone);
        Assert.Equal(["clean", "clean"], this.log);
        routine.Dispose();
        Assert.Equal(2, this.log.Count);
    }

    [Fact]
    public void AnExceptionInsideEndsAllAndCleansUp()
    {
        var routine = new Routine(this.Guarded(Broken()));
        Assert.True(routine.Update(this.now));
        Assert.Equal("Too bad.", routine.Problem);
        Assert.Equal(["clean"], this.log);
    }

    [Fact]
    public void AnExceptionInAConditionEndsItToo()
    {
        var routine = new Routine(this.Guarded(this.Wait(() => throw new RoutineException("Closed."), null)));
        Assert.True(routine.Update(this.now));
        Assert.Equal("Closed.", routine.Problem);
        Assert.Equal(["clean"], this.log);
    }

    private static IEnumerable<Step> Broken()
    {
        yield return Step.Wait(0);
        throw new RoutineException("Too bad.");
    }

    [Fact]
    public void GoesOnAfterSomethingThatMayFail()
    {
        IEnumerable<Step> Careful()
        {
            yield return Step.Try(this.Guarded(this.Wait(() => false, "Too late.")), this.log.Add);
            this.log.Add("on");
            throw new RoutineException("At last.");
        }

        var routine = new Routine(Careful());
        Assert.False(this.After(routine, 0));
        Assert.True(this.After(routine, 6) || this.After(routine, 0));
        Assert.Equal(["clean", "Too late.", "on"], this.log);
        Assert.Equal("At last.", routine.Problem);
    }

    private bool After(Routine routine, double seconds)
    {
        this.now = this.now.AddSeconds(seconds);
        return routine.Update(this.now);
    }

    private IEnumerable<Step> Two()
    {
        this.log.Add("one");
        yield return Step.Wait(1);
        this.log.Add("two");
    }

    private IEnumerable<Step> Wait(Func<bool> condition, string? problem)
    {
        yield return Step.Until(condition, 5, problem);
        this.log.Add("after");
    }

    private IEnumerable<Step> Nested()
    {
        this.log.Add("start");
        yield return Step.Do(this.Two());
        this.log.Add("end");
    }

    private IEnumerable<Step> Guarded(IEnumerable<Step> inner)
    {
        try
        {
            yield return Step.Do(inner);
        }
        finally
        {
            this.log.Add("clean");
        }
    }
}
