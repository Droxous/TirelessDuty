namespace TirelessDuty.Core.Tests;

public class ChoreListTests
{
    [Fact]
    public void WaitsUntilTheBagsAreFull()
    {
        ChoreSetting[] list = [new() { Kind = ChoreKind.Deliver, Times = ChoreTime.After, SlotsBelow = 20 }];
        Assert.Empty(ChoreList.Due(list, ChoreTime.After, 1, 20));
        Assert.Equal([ChoreKind.Deliver], ChoreList.Due(list, ChoreTime.After, 1, 19));
    }

    [Fact]
    public void KeepsTheOrderOfThePlayerAndAddsWhatIsNew()
    {
        List<ChoreSetting> list =
        [
            new() { Kind = ChoreKind.Desynth, Times = ChoreTime.After },
            new() { Kind = ChoreKind.Repair, Times = ChoreTime.Never },
            new() { Kind = ChoreKind.Desynth, Times = ChoreTime.Before },
            new() { Kind = (ChoreKind)999, Times = ChoreTime.Before },
        ];
        ChoreList.Complete(list);
        Assert.Equal(Enum.GetValues<ChoreKind>().Length, list.Count);
        Assert.Equal((ChoreKind.Desynth, ChoreTime.After), (list[0].Kind, list[0].Times));
        Assert.Equal((ChoreKind.Repair, ChoreTime.Never), (list[1].Kind, list[1].Times));
    }

    [Fact]
    public void NothingThatGivesSomethingAwayIsOnFromTheStart()
    {
        List<ChoreSetting> list = [];
        ChoreList.Complete(list);
        Assert.Equal([ChoreKind.Repair, ChoreKind.Commands], list.Where(x => x.Times != ChoreTime.Never).Select(x => x.Kind));
    }

    [Fact]
    public void OnlyEveryFewRunsBetweenButAlwaysBeforeAndAfter()
    {
        ChoreSetting[] list =
        [
            new() { Kind = ChoreKind.Materia, Times = ChoreTime.Before | ChoreTime.Between | ChoreTime.After, Every = 3 },
            new() { Kind = ChoreKind.Repair, Times = ChoreTime.Between, Every = 0 },
        ];
        Assert.Equal([ChoreKind.Repair], ChoreList.Due(list, ChoreTime.Between, 2, 50));
        Assert.Equal([ChoreKind.Materia, ChoreKind.Repair], ChoreList.Due(list, ChoreTime.Between, 3, 50));
        Assert.Equal([ChoreKind.Materia], ChoreList.Due(list, ChoreTime.Before, 0, 50));
        Assert.Equal([ChoreKind.Materia], ChoreList.Due(list, ChoreTime.After, 4, 50));
        Assert.Empty(ChoreList.Due(list, ChoreTime.Never, 3, 50));
    }
}
