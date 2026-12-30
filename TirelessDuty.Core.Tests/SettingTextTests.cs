namespace TirelessDuty.Core.Tests;

public class SettingTextTests
{
    private sealed class Sample
    {
        public bool Loot { get; set; }

        public int Delay { get; set; } = 3;

        public float Range { get; set; }

        public JobOrder Order { get; set; }

        public List<int> Many { get; set; } = [];
    }

    private readonly Sample sample = new();

    [Fact]
    public void ReadsEachKind()
    {
        Assert.Equal("Loot = True", this.Set("loot", ""));
        this.Set("Loot", "off");
        this.Set("Delay", "12");
        this.Set("Range", "2.5");
        this.Set("Order", "highestfirst");
        Assert.Equal((false, 12, 2.5f, JobOrder.HighestFirst), (this.sample.Loot, this.sample.Delay, this.sample.Range, this.sample.Order));
        Assert.Equal(["Delay = 12", "Loot = False", "Order = HighestFirst", "Range = 2.5"], SettingText.List(typeof(Sample).GetProperties(), this.sample));
    }

    [Theory]
    [InlineData("Many", "1")]
    [InlineData("Nothing", "1")]
    [InlineData("Delay", "-1")]
    [InlineData("Delay", "")]
    [InlineData("Loot", "maybe")]
    [InlineData("Order", "1")]
    public void RefusesWhatDoesNotFit(string name, string value)
    {
        Assert.Throws<FormatException>(() => this.Set(name, value));
        Assert.Equal(3, this.sample.Delay);
    }

    private string Set(string name, string value) => SettingText.Set(typeof(Sample).GetProperties(), this.sample, name, value);
}
