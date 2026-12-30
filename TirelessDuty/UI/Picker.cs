using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace TirelessDuty.UI;

/// <summary>Finds one thing among many by its name.</summary>
internal sealed class Picker(Widgets ui, Func<IEnumerable<(uint Id, string Name)>> source)
{
    private const int Most = 60;

    // Going through the game's lists on every frame would be a waste.
    private List<(uint Id, string Name)>? all;
    private string search = "";

    /// <summary>The name of something that was picked before.</summary>
    public string Name(uint id) => this.All.FirstOrDefault(x => x.Id == id).Name ?? $"Number {id}";

    /// <summary>A button that opens the list. Returns what was picked in this moment, or null.</summary>
    public uint? Draw(string id, string label)
    {
        using var scope = ImRaii.PushId(id);
        if (ui.Button("open", FontAwesomeIcon.Plus, label))
        {
            this.search = "";
            ImGui.OpenPopup("list");
        }

        ImGui.SetNextWindowSize(ui.S(340, 320));
        using var popup = ImRaii.Popup("list");
        if (!popup)
            return null;

        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##search", Language.Of("Search"), ref this.search, 64);
        using var list = ImRaii.Child("results", Vector2.Zero);
        if (!list)
            return null;

        var found = this.All.Where(x => x.Name.Contains(this.search.Trim(), StringComparison.CurrentCultureIgnoreCase)).Take(Most + 1).ToList();
        uint? picked = null;
        foreach (var (number, name) in found.Take(Most))
        {
            if (ImGui.Selectable($"{name}##{number}"))
                picked = number;
        }

        if (found.Count == 0)
            Widgets.Text("Nothing has that name.", Theme.Muted);
        else if (found.Count > Most)
            Widgets.Text("Type more to see the rest.", Theme.Faint);
        if (picked is not null)
            ImGui.CloseCurrentPopup();
        return picked;
    }

    private List<(uint Id, string Name)> All => this.all ??= [.. source().Where(x => x.Name.Length > 0)];
}
