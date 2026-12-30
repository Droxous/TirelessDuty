using Dalamud.Bindings.ImGui;
using TirelessDuty.UI;

namespace TirelessDuty.DeepDungeons;

/// <summary>The settings of the deep dungeons.</summary>
internal sealed class DeepDungeonPanel(App app, Widgets ui)
{
    private DeepDungeonSettings Settings => app.Config.DeepDungeon;

    public void Draw()
    {
        ui.SectionTitle("Save", "The Palace of the Dead, Heaven-on-High, Eureka Orthos and Pilgrim's Traverse have two saves each.");
        foreach (var save in (int[])[1, 2])
        {
            if (save > 1)
                ImGui.SameLine();
            if (!ImGui.RadioButton(Language.Of($"Save number {save}"), this.Settings.Save == save))
                continue;
            this.Settings.Save = save;
            app.ConfigChanged();
        }

        this.Toggle("Reset the save to begin again", this.Settings.StartsOver, x => this.Settings.StartsOver = x,
            "For several runs of the same floors. The save and its progress are deleted for good. This only happens to a save that Tireless Duty took to the last floor of an entry itself, without a stop or a pause since then. Off: it stops and tells you.");

        ui.SectionTitle("On a floor");
        this.Toggle("Clear every floor", this.Settings.Clears, x => this.Settings.Clears = x,
            "Sees every room and fights everyone, for more experience. Off: goes down as soon as the passage is open.");
        this.Number("% health below which to rest after a fight", this.Settings.RestBelow, 0, 95, x => this.Settings.RestBelow = x);
        this.Toggle("Walk around traps", this.Settings.AvoidTraps, x => this.Settings.AvoidTraps = x,
            "Those that can be seen. With Palantir also the places where others found some, as far as there is another way.");
        this.Toggle("Use pomanders", this.Settings.UsePomanders, x => this.Settings.UsePomanders = x,
            "Strength and steel are kept for the bosses. Most others are used when you can't carry more of them. What brings mimics or changes your form is never used.");
        this.Toggle("Use the healing potions of the dungeon", this.Settings.UsePotions, x => this.Settings.UsePotions = x, "In a fight, when you have some.");

        ui.SectionTitle("Chests");
        this.Toggle("Gold", this.Settings.OpenGold, x => this.Settings.OpenGold = x, "Pomanders.");
        this.Toggle("Silver", this.Settings.OpenSilver, x => this.Settings.OpenSilver = x, "Better aetherpool gear. They can explode, so they are only opened with enough health.");
        this.Toggle("Bronze", this.Settings.OpenBronze, x => this.Settings.OpenBronze = x);
        this.Toggle("Not the kind that can be a mimic", this.Settings.AvoidMimics, x => this.Settings.AvoidMimics = x,
            "First that is the bronze ones, then the silver ones, and deep down the gold ones.");
    }

    private void Toggle(string label, bool value, Action<bool> set, string? help = null) => ui.Toggle(label, value, x =>
    {
        set(x);
        app.ConfigChanged();
    }, help);

    private void Number(string label, int value, int min, int max, Action<int> set) => ui.Number(label, value, min, max, x =>
    {
        set(x);
        app.ConfigChanged();
    });
}
