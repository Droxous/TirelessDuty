namespace TirelessDuty.Core.Tests;

public class CompanionTests
{
    private const uint Paladin = 19;

    private static readonly TrustMember[] Scions =
    [
        new(0, 0, "Alphinaud", 40, 90, false),
        new(1, 1, "Alisaie", 35, 80, false),
        new(2, 2, "Thancred", 37, 85, false),
        new(3, 3, "Urianger", 33, 82, false),
        new(4, 4, "Y'shtola", 25, 88, false),
        new(5, 5, "Ryne", 30, 80, true),
        new(6, 8, "G'raha Tia", 25, 81, false),
    ];

    [Fact]
    public void LowestFirstKeepsTheRolesRight()
    {
        var party = CompanionRules.Choose(Scions, JobGroups.RoleOf(Paladin), 71, TrustChoice.LevelThem, []);
        Assert.Equal(["Alisaie", "G'raha Tia", "Urianger"], party.Select(x => x.Name));
    }

    [Fact]
    public void HighestFirstWhenThePlayerLevels()
    {
        var party = CompanionRules.Choose(Scions, JobRole.Tank, 71, TrustChoice.LevelMe, []);
        Assert.Equal(["Alphinaud", "Y'shtola", "G'raha Tia"], party.Select(x => x.Name));
    }

    [Theory]
    [InlineData(JobRole.Tank)]
    [InlineData(JobRole.Healer)]
    [InlineData(JobRole.Melee)]
    [InlineData(JobRole.Ranged)]
    public void EveryRoleGetsAPartyThatTheGameAllows(JobRole player)
    {
        foreach (var choice in Enum.GetValues<TrustChoice>())
        {
            var party = CompanionRules.Choose(Scions, player, 71, choice, ["Thancred", "Ryne"]);
            Assert.Equal(3, party.Count);
            var roles = party.Where(x => !x.FitsAnywhere).Select(x => x.Role).Append(player).ToList();
            Assert.True(roles.Count(x => x == JobRole.Tank) <= 1);
            Assert.True(roles.Count(x => x == JobRole.Healer) <= 1);
            Assert.True(roles.Count(x => x is JobRole.Melee or JobRole.Ranged) <= 2);
        }
    }

    [Fact]
    public void OwnChoiceComesFirstAsFarAsItFits()
    {
        var party = CompanionRules.Choose(Scions, JobRole.Healer, 71, TrustChoice.Own, ["Thancred", "Urianger", "Ryne"]);
        Assert.Contains(party, x => x.Name == "Thancred");
        Assert.Contains(party, x => x.Name == "Ryne");
        Assert.DoesNotContain(party, x => x.Name == "Urianger");
    }

    [Fact]
    public void NobodyBelowTheLevelOfTheDutyComesAlong() =>
        Assert.All(CompanionRules.Choose(Scions, JobRole.Tank, 82, TrustChoice.LevelThem, []), x => Assert.True(x.Level >= 82));

    [Fact]
    public void TheLowestOneDecidesAboutTheLevel()
    {
        Assert.Equal(80, CompanionRules.LevelOf(Scions, JobRole.Tank, 90, TrustChoice.LevelThem, []));
        Assert.Equal(81, CompanionRules.LevelOf(Scions, JobRole.Tank, 90, TrustChoice.LevelMe, []));
        Assert.Equal(75, CompanionRules.LevelOf(Scions, JobRole.Tank, 75, TrustChoice.LevelMe, []));
        Assert.Equal(0, CompanionRules.LevelOf([], JobRole.Tank, 90, TrustChoice.LevelMe, []));
    }

    [Fact]
    public void ASquadronTakesTheLowestWhoFit()
    {
        SquadronMember[] members = [new(0, 0, 40, true), new(1, 2, 30, false), new(2, 5, 50, false), new(3, 3, 25, false), new(4, 6, 33, true), new(5, 4, 32, false)];
        Assert.Equal([1, 5, 2], CompanionRules.Choose(members, JobRole.Melee, 30).Select(x => x.Index).OrderBy(x => Array.IndexOf([1, 5, 2], x)));
        Assert.Equal(3, CompanionRules.Choose(members, JobRole.Tank, 20).Count);
        Assert.Equal(2, CompanionRules.Choose(members, JobRole.Healer, 33).Count);
    }
}
