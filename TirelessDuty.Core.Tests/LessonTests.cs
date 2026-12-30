using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class LessonTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly LessonView Quiet = new() { Now = Now, CanTalk = true };

    [Fact]
    public void TalksAtFirstAndWhenTheSignSaysSo()
    {
        var talk = new LessonTalk(false);
        Assert.False(talk.WantsToTalk(Quiet with { CanTalk = false }));
        Assert.True(talk.WantsToTalk(Quiet));
        talk.Talked();
        // The master stays there during some lessons.
        Assert.False(talk.WantsToTalk(Quiet));
        Assert.False(talk.WantsToTalk(Quiet with { Icon = 71325, IsBusy = true }));
        Assert.True(talk.WantsToTalk(Quiet with { Icon = 71325 }));
        Assert.False(talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(10) }));
        Assert.True(talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(21) }));
    }

    [Fact]
    public void GivesTheLessonTimeAfterEveryTalk()
    {
        var talk = new LessonTalk(false);
        var talks = 0;
        for (var second = 0; second < 600; second++)
        {
            if (!talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(second) }))
                continue;
            talks++;
            talk.Talked();
            talk.Talked();
        }

        // Not one after the other, but one every 20 seconds.
        Assert.InRange(talks, 25, 31);
        Assert.Equal(talks, talk.TalksInVain);
        Assert.False(talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(601), IsBusy = true }));
        Assert.Equal(0, talk.TalksInVain);
    }

    [Fact]
    public void WalksOnInsteadOfWaitingForTheMaster()
    {
        var talk = new LessonTalk(false);
        talk.Talked();
        Assert.False(talk.WantsToTalk(Quiet with { IsUnderway = true }));
        Assert.False(talk.WantsToTalk(Quiet with { IsUnderway = true, Now = Now.AddSeconds(60) }));
        Assert.True(talk.WantsToTalk(Quiet with { IsUnderway = true, Now = Now.AddSeconds(61), Icon = 71325 }));
    }

    [Fact]
    public void ATacticalLessonWaitsForTheSign()
    {
        var talk = new LessonTalk(true);
        Assert.False(talk.WantsToTalk(Quiet));
        Assert.False(talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(60) }));
        Assert.True(talk.WantsToTalk(Quiet with { Now = Now.AddSeconds(61), Icon = 61721 }));
    }

    [Fact]
    public void ChoosesTheFinalChallengeAndConfirmsIt()
    {
        var talk = new LessonTalk(true);
        Assert.Equal(LessonAnswer.No, talk.Answer(Quiet with { HasQuestion = true }));
        Assert.Equal(LessonAnswer.None, talk.Answer(Quiet with { HasMenu = true }));
        Assert.Equal(LessonAnswer.First, talk.Answer(Quiet with { Now = Now.AddSeconds(2), HasMenu = true }));
        Assert.Equal(LessonAnswer.Yes, talk.Answer(Quiet with { Now = Now.AddSeconds(4), HasQuestion = true }));
        Assert.Equal(LessonAnswer.Reward, talk.Answer(Quiet with { Now = Now.AddSeconds(6), HasReward = true }));
    }

    [Fact]
    public void DoesNotRefuseForever()
    {
        var talk = new LessonTalk(true);
        var answers = Enumerable.Range(0, 4).Select(x => talk.Answer(Quiet with { Now = Now.AddSeconds(x * 2), HasQuestion = true }));
        Assert.Equal([LessonAnswer.No, LessonAnswer.No, LessonAnswer.No, LessonAnswer.Yes], answers);
        Assert.Equal(LessonAnswer.Yes, new LessonTalk(false).Answer(Quiet with { HasQuestion = true }));
    }

    [Fact]
    public void ATankFreesTheOthersAndDamageDealersHelp()
    {
        LessonEnemy[] enemies = [new(1, 5498, 3, false, false), new(2, 5499, 9, false, true), new(3, 5498, 6, true, true)];
        Assert.Equal(2u, Lessons.Choose(LessonKind.Fight, JobRole.Tank, enemies, 2)!.Id);
        Assert.Equal(3u, Lessons.Choose(LessonKind.Fight, JobRole.Ranged, enemies, 1)!.Id);
        Assert.Equal(2u, Lessons.Choose(LessonKind.Reinforcements, JobRole.Melee, enemies, 1)!.Id);
        Assert.Null(Lessons.Choose(LessonKind.Fight, JobRole.Tank, [], 0));
        Assert.Equal(1u, Lessons.Choose(LessonKind.Fight, JobRole.Tank, [enemies[0]], 0)!.Id);
    }

    [Fact]
    public void WalksFromPlaceToPlaceWhileNothingHappens()
    {
        var tour = new LessonTour([Vector3.UnitX, Vector3.UnitY], TimeSpan.FromSeconds(10));
        Assert.Equal(Vector3.UnitX, tour.Next(Now, false));
        Assert.Equal(Vector3.UnitX, tour.Next(Now, true));
        tour.Wait();
        Assert.Equal(Vector3.UnitX, tour.Next(Now.AddSeconds(15), true));
        Assert.Equal(Vector3.UnitY, tour.Next(Now.AddSeconds(25), true));
        Assert.Equal(Vector3.UnitY, tour.Next(Now.AddSeconds(60), true));
    }
}
