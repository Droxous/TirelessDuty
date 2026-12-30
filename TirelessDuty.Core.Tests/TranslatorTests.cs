namespace TirelessDuty.Core.Tests;

public class TranslatorTests
{
    private static readonly Translator German = new(new Dictionary<string, string>
    {
        ["Start"] = "Starten",
        ["Tank"] = "Verteidiger",
        ["In the queue"] = "In der Warteschlange",
        ["Crafting"] = "Handwerken",
        ["Meanwhile: {0}"] = "Währenddessen: {0}",
        ["Queueing for {0}"] = "Anmeldung für {0}",
        ["{0} run{1}"] = "{0} Läufe",
        ["{0} of {1} done"] = "{1} geplant, {0} erledigt",
        ["Tanks {0}/{1}{2}"] = "Tanks {0}/{1}{2}",
        ["about {0} min on average"] = "etwa {0} Min.",
        ["Please walk on yourself. Tireless Duty goes on fighting."] = "Bitte lauf selbst weiter. Tireless Duty kämpft weiter.",
        ["Step {0} failed."] = "Schritt {0} ging schief.",
        ["Use {{braces}}"] = "Nimm {{Klammern}}",
        ["{0} {1}"] = "{1} {0}",
        ["{0} of {1}"] = "{0} von {1}",
    }, true);

    [Theory]
    [InlineData("Start", "Starten")]
    [InlineData("Start###run", "Starten###run")]
    [InlineData("Something new", "Something new")]
    [InlineData("12:30", "12:30")]
    [InlineData("", "")]
    [InlineData("tank", "Verteidiger")]
    [InlineData("  Start ", "  Starten ")]
    [InlineData("Queueing for Sastasha", "Anmeldung für Sastasha")]
    [InlineData("Queueing for Tank", "Anmeldung für Verteidiger")]
    [InlineData("3 runs", "3 Läufe")]
    [InlineData("2 of 5 done", "5 geplant, 2 erledigt")]
    [InlineData("Tanks 1/2, about 5 min on average", "Tanks 1/2, etwa 5 Min.")]
    [InlineData("In the queue. Tanks 1/2. Meanwhile: Crafting", "In der Warteschlange. Tanks 1/2. Währenddessen: Handwerken")]
    [InlineData("Step 4 failed. Please walk on yourself. Tireless Duty goes on fighting.", "Schritt 4 ging schief. Bitte lauf selbst weiter. Tireless Duty kämpft weiter.")]
    [InlineData("Who knows? In the queue", "Who knows? In der Warteschlange")]
    [InlineData("3 of 5", "3 von 5")]
    [InlineData("The Tower of Babil", "The Tower of Babil")]
    [InlineData("Farm party. .", "Farm party. .")]
    [InlineData("come . . .", "come . . .")]
    [InlineData("Use {braces}", "Nimm {Klammern}")]
    public void Translates(string english, string german)
    {
        Assert.Equal(german, German.Translate(english));
        Assert.Equal(german, German.Translate(english));
    }

    [Fact]
    public void OtherLanguagesGoOnInLowerCase()
    {
        var french = new Translator(new Dictionary<string, string> { ["In the queue"] = "En file", ["Damage"] = "DPS" });
        Assert.Equal("en file", french.Translate("in the queue"));
        Assert.Equal("DPS", french.Translate("damage"));
    }
}
