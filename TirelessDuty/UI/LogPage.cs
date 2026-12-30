using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;

namespace TirelessDuty.UI;

/// <summary>What happened since the game was started.</summary>
internal sealed class LogPage(App app, Widgets ui)
{
    private string search = "";
    private bool onlyProblems;

    // Only looked through again when something changed.
    private (string Search, bool OnlyProblems, int Written) seen = ("", false, -1);
    private List<LogLine> shown = [];

    public void Draw()
    {
        ui.Heading("Log");
        ImGui.SetNextItemWidth(240 * app.Scale);
        ImGui.InputTextWithHint("##search", Language.Of("Search"), ref this.search, 64);
        ImGui.SameLine();
        ui.Toggle("Only problems", this.onlyProblems, x => this.onlyProblems = x);
        var now = (this.search, this.onlyProblems, app.Session.Log.Written);
        if (now != this.seen)
        {
            this.seen = now;
            this.shown = app.Session.Log.Find(this.search, this.onlyProblems);
        }

        if (ui.Button("copy", FontAwesomeIcon.Copy, "Copy what is shown", enabled: this.shown.Count > 0))
            ImGui.SetClipboardText(string.Join(Environment.NewLine, this.shown));
        ImGui.SameLine();
        if (ui.Button("clear", FontAwesomeIcon.Trash, "Clear", enabled: app.Session.Log.Lines.Count > 0))
            app.Session.Log.Clear();

        if (this.shown.Count == 0)
        {
            ui.Empty(FontAwesomeIcon.List, "Nothing here", "What Tireless Duty does shows up here, the latest first.");
            return;
        }

        using var table = ImRaii.Table("log", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupColumn(Language.Of("time"), ImGuiTableColumnFlags.WidthFixed, 70 * app.Scale);
        ImGui.TableSetupColumn(Language.Of("text"), ImGuiTableColumnFlags.WidthStretch);
        foreach (var line in this.shown.AsEnumerable().Reverse())
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Widgets.Text($"{line.Time:HH:mm:ss}", Theme.Faint);
            ImGui.TableNextColumn();
            Widgets.Wrapped(line.Text, line.IsProblem ? Theme.Warning : Theme.Text);
        }
    }
}
