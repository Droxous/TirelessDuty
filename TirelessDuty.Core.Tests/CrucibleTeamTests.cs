namespace TirelessDuty.Core.Tests;

public class CrucibleTeamTests
{
    /// <summary>Twenty familiars. The higher the number, the higher the rank, two of each.</summary>
    private static readonly Familiar[] Owned = [.. Enumerable.Range(1, 20).Select(x => new Familiar((uint)x, x % 2 + 1, x / 2, x % 2 * 100))];

    [Fact]
    public void StrongestFillTheBoard()
    {
        var team = CrucibleTeams.Choose(Owned, new CrucibleTeamOptions(), 12);
        Assert.Equal(12, team.Count);
        Assert.Equal([20u, 18, 19, 16, 17], team.Take(5));
    }

    [Fact]
    public void StrongestKeepToTheLimitOfThePlayer() =>
        Assert.Equal([20u, 18, 19, 16], CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Most = 4 }, 12));

    [Fact]
    public void FavoritesComeFirstAmongEqualsOnly() =>
        Assert.Equal([20u, 19, 18], CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Most = 3, Favorites = [1, 19] }, 12));

    [Theory]
    [InlineData(CrucibleLeveling.WholeTeam, 10)]
    [InlineData(CrucibleLeveling.ThreeFewer, 7)]
    [InlineData(CrucibleLeveling.OnlyThree, 3)]
    [InlineData(CrucibleLeveling.WithStrongest, 8)]
    public void LevelingTakesTheLowestAlong(CrucibleLeveling leveling, int size)
    {
        var team = CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Choice = CrucibleTeamChoice.Leveling, Leveling = leveling }, 10);
        Assert.Equal(size, team.Count);
        Assert.Contains(1u, team);
        Assert.Equal(leveling == CrucibleLeveling.WithStrongest, team.Contains(20u));
    }

    [Fact]
    public void LessExperienceGoesFirstWithinARank() =>
        // 2 and 3 have the same rank, and 3 is closer to the next one.
        Assert.Equal([1u, 2, 3], CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Choice = CrucibleTeamChoice.Leveling, Leveling = CrucibleLeveling.OnlyThree }, 10));

    [Fact]
    public void SmallCollectionIsntPaddedWithTheSameOnes()
    {
        var options = new CrucibleTeamOptions { Choice = CrucibleTeamChoice.Leveling, Leveling = CrucibleLeveling.WithStrongest };
        Assert.Equal([4u, 2, 3, 1], CrucibleTeams.Choose(Owned.Take(4), options, 10));
    }

    [Fact]
    public void AvoidedAndOtherFamiliesStayAtHome()
    {
        var team = CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Family = 1, Avoided = [20] }, 15);
        Assert.Equal(9, team.Count);
        Assert.All(team, x => Assert.Equal(0u, x % 2));
        Assert.DoesNotContain(20u, team);
    }

    [Fact]
    public void OwnTeamKeepsItsOrderAndOnlyWhoIsThere() =>
        Assert.Equal([7u, 3], CrucibleTeams.Choose(Owned, new CrucibleTeamOptions { Choice = CrucibleTeamChoice.Own, Own = [7, 99, 3, 7] }, 10));

    [Fact]
    public void TheDeadAndTheBadlyHurtDontFight()
    {
        TeamMember[] team = [Member(0, 1, 30, 0), Member(1, 2, 25, 20), Member(2, 3, 20), Member(3, 4, 10), Member(4, 5, 9)];
        Assert.Equal([3u, 4, 5], new CrucibleLineup([], []).Fighters(team).Select(x => x.Number));
        Assert.Equal([3u, 4, 2], new CrucibleLineup([], []).Fighters(team[..4]).Select(x => x.Number));
    }

    [Fact]
    public void SparedOnesFightWhenNobodyElseIsLeft()
    {
        TeamMember[] team = [Member(0, 1, 30), Member(1, 2, 25), Member(2, 3, 20), Member(3, 4, 10)];
        Assert.Equal([2u, 3, 4], new CrucibleLineup([], [1]).Fighters(team).Select(x => x.Number));
        Assert.Equal([3u, 1, 2], new CrucibleLineup([], [1, 2]).Fighters(team[..3]).Select(x => x.Number));
    }

    [Fact]
    public void ClicksLeadToTheWantedFighters()
    {
        // Whoever is picked before moves up when one in front of them goes.
        var numbers = new uint[] { 1, 2, 3, 4, 5 };
        List<uint> picked = [5, 2];
        TeamMember[] wanted = [Member(0, 1, 1), Member(1, 2, 1), Member(2, 3, 1)];
        var clicks = 0;
        while (CrucibleLineup.NextClick(Team(), wanted) is { } row)
        {
            Assert.True(++clicks < 10);
            if (!picked.Remove(numbers[row]))
                picked.Add(numbers[row]);
        }

        Assert.Equal([1u, 2, 3], picked);
        return;

        TeamMember[] Team() => [.. numbers.Select((x, i) => Member(i, x, 1) with { Slot = picked.Contains(x) ? picked.IndexOf(x) : null })];
    }

    [Fact]
    public void ClicksRemoveOneTooMany()
    {
        TeamMember[] team = [Member(0, 1, 1) with { Slot = 0 }, Member(1, 2, 1) with { Slot = 1 }];
        Assert.Equal(1, CrucibleLineup.NextClick(team, [team[0]]));
        Assert.Null(CrucibleLineup.NextClick(team, team));
    }

    [Fact]
    public void TheTwoWorstRest()
    {
        TeamMember[] team = [Member(0, 1, 1, 50), Member(1, 2, 1, 10), Member(2, 3, 1, 0), Member(3, 4, 1, 30), Member(4, 5, 1, 90)];
        Assert.Equal([2u, 4], CrucibleLineup.Sleepers(team, 60).Select(x => x.Number));
        Assert.Empty(CrucibleLineup.Sleepers(team[4..], 60));
    }

    [Fact]
    public void NobodyEatsTheSameTwiceOrTooMuch()
    {
        TeamMember[] team =
        [
            Member(0, 1, 9) with { MostMeals = 2, Meals = 1, Food = [144] },
            Member(1, 2, 8) with { MostMeals = 1, Meals = 1, Food = [145] },
            Member(2, 3, 7) with { MostMeals = 2 },
            Member(3, 4, 6) with { MostMeals = 2, IsDisabled = true },
            Member(4, 5, 5, 0) with { MostMeals = 2 },
        ];
        Assert.Equal([3u], new CrucibleLineup([], []).Eaters(team, 144).Select(x => x.Number));
        Assert.Equal([1u, 3], new CrucibleLineup([], []).Eaters(team, 146).Select(x => x.Number));
    }

    private static TeamMember Member(int row, uint number, int rank, uint health = 100) => new(row, number, rank, health, 100, null, false, 0, 0, []);
}
