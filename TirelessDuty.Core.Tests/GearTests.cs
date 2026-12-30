namespace TirelessDuty.Core.Tests;

public class GearTests
{
    private static readonly GearPiece Spare = new() { ItemId = 1, ItemLevel = 600, Rarity = 2, DesynthSkill = 580, Seals = 900 };

    public static TheoryData<GearPiece> Kept =>
    [
        Spare with { IsInGearset = true }, Spare with { IsUpgrade = true }, Spare with { HasMateria = true },
        Spare with { IsPersonal = true }, Spare with { IsKeepsake = true }, Spare with { IsBonded = true },
    ];

    [Theory]
    [MemberData(nameof(Kept))]
    public void WhatMattersIsNeverGivenAway(GearPiece piece)
    {
        Assert.False(GearRules.ShouldDesynth(piece, new DesynthRules(), 1000));
        Assert.False(GearRules.ShouldDeliver(piece, [piece]));
    }

    [Fact]
    public void ASpareCopyIsNotDeliveredWhileAnotherOneMatters() =>
        Assert.False(GearRules.ShouldDeliver(Spare, [Spare, Spare with { IsHq = true, IsInGearset = true }]));

    [Fact]
    public void SparesAreDesynthesizedAndDelivered()
    {
        Assert.True(GearRules.ShouldDesynth(Spare, new DesynthRules(), 1000));
        Assert.True(GearRules.ShouldDeliver(Spare, [Spare]));
        Assert.False(GearRules.ShouldDesynth(Spare with { DesynthSkill = 0 }, new DesynthRules(), 1000));
        Assert.False(GearRules.ShouldDesynth(Spare with { IsHq = true }, new DesynthRules { NormalOnly = true }, 1000));
        Assert.False(GearRules.ShouldDeliver(Spare with { Seals = 0 }, [Spare]));
    }

    [Theory]
    [InlineData(580, 1000, true)]
    [InlineData(649.9f, 1000, true)]
    [InlineData(650, 1000, false)]
    [InlineData(610, 610, false)]
    public void OnlyForSkillStopsAtTheLimit(float skill, float highest, bool expected) =>
        Assert.Equal(expected, GearRules.ShouldDesynth(Spare with { DesynthSkill = skill }, new DesynthRules { OnlyForSkill = true, SkillAbove = 50 }, highest));

    [Fact]
    public void BetterThanTheWeakerRingIsAnUpgrade()
    {
        int[] worn = [700, 0, 690, 610];
        Assert.True(GearRules.IsUpgrade(620, [2, 3], worn));
        Assert.True(GearRules.IsUpgrade(1, [1], worn));
        Assert.False(GearRules.IsUpgrade(610, [2, 3], worn));
        Assert.False(GearRules.IsUpgrade(900, [12], worn));
    }
}
