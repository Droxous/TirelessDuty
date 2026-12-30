using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class PathRecorderTests
{
    private readonly PathRecorder recorder = new(1036, "Test");

    private static Moment At(float x) => new(new Vector3(x, 0, 0), false, false, true, false);

    private void Walk(float from, float to)
    {
        for (var x = from; x <= to; x++)
            this.recorder.Observe(At(x));
    }

    private string Written => string.Join(" ", this.recorder.Steps.Select(x => $"{x.Kind}{x.At?.X}"));

    [Fact]
    public void WritesDownTheWayAndItsBosses()
    {
        this.Walk(0, 30);
        this.recorder.Observe(At(31) with { InCombat = true });
        this.recorder.Observe(At(45) with { InCombat = true, InBossFight = true });
        this.recorder.Observe(At(50) with { InCombat = true, InBossFight = true });
        this.Walk(50, 60);
        Assert.Equal("Move0 Move12 Move24 Boss30 Move50", this.Written);
        Assert.Equal(1, this.recorder.Bosses);
    }

    [Fact]
    public void AnObjectIsWrittenDownOnce()
    {
        this.Walk(0, 5);
        for (var i = 0; i < 5; i++)
            this.recorder.Observe(At(5) with { IsReady = false, UsedObject = 2000211 });
        this.recorder.Observe(At(500));
        this.recorder.Observe(At(501) with { IsReady = false, UsedObject = 7, IsCoffer = true });
        Assert.Equal("Move0 Interact5 Move500 Treasure501", this.Written);
        Assert.Equal("2000211", this.recorder.Steps[1].Arg(0));
        Assert.Equal(StepScope.Loot, this.recorder.Steps[3].Scope);
    }

    [Fact]
    public void TheWayBackAfterADefeatIsLeftOut()
    {
        this.Walk(0, 60);
        this.recorder.Observe(At(70) with { IsDead = true });
        this.Walk(0, 80);
        Assert.Equal("Move0 Move12 Move24 Move36 Move48 Move60 Move72", this.Written);
    }

    [Fact]
    public void WhatWasRecordedCanBePlayed()
    {
        this.Walk(0, 30);
        var world = new FakeWorld();
        Assert.Equal(RunnerState.Done, world.Play(new PathRunner(new PathCursor(this.recorder.Finish(), new RunStyle(false, false, true))), 5));
        this.recorder.Undo();
        Assert.Equal(2, this.recorder.Count);
    }
}
