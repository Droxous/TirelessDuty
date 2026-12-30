using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;

namespace TirelessDuty.UI;

/// <summary>Whether everything is ready, and a duty to try it out.</summary>
internal sealed class CheckPage(App app, Widgets ui)
{
    private string? problem;

    public void Draw()
    {
        var check = app.CheckUp;
        ui.Heading("Check", "Looks at your plugins, gear, paths and list, and can play one easy dungeon with NPCs to see that all of it works.");
        if (ui.Button("look", FontAwesomeIcon.Search, "Look again"))
            check.Look();
        ImGui.SameLine();
        if (ui.Button("test", FontAwesomeIcon.Play, check.IsTesting ? "Test run is going on" : "Start a test run", Theme.Accent, !app.Session.IsRunning && Svc.ClientState.IsLoggedIn))
            this.problem = check.Start();
        ui.Tooltip("Stay close by: it is there to find out what doesn't work yet.");
        ImGui.SameLine();
        if (ui.Button("copy", FontAwesomeIcon.Copy, "Copy the report", enabled: check.Checks.Count > 0))
            ImGui.SetClipboardText(check.Report());
        ui.Tooltip("Everything on this page and what happened during the last run, to ask for help with. Your name isn't in it.");
        if (this.problem is not null)
            Widgets.Wrapped(this.problem, Theme.Warning);

        if (check.Checks.Count == 0)
            check.Look();
        if (check.Result is { } result)
        {
            ui.SectionTitle("Test run", $"{result.Duty}: {(result.IsGood ? "passed" : "not passed")}. {result.End}");
            this.DrawChecks("result", result.Checks());
        }

        ui.SectionTitle("Ready");
        this.DrawChecks("checks", check.Checks);
    }

    private void DrawChecks(string id, IReadOnlyList<Check> checks)
    {
        using var table = ImRaii.Table(id, 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;
        ImGui.TableSetupColumn(Language.Of("result"), ImGuiTableColumnFlags.WidthFixed, 24 * app.Scale);
        ImGui.TableSetupColumn(Language.Of("topic"), ImGuiTableColumnFlags.WidthFixed, 240 * app.Scale);
        ImGui.TableSetupColumn(Language.Of("text"), ImGuiTableColumnFlags.WidthStretch);
        foreach (var check in checks)
        {
            var (icon, color) = check.Result switch
            {
                CheckResult.Good => (FontAwesomeIcon.Check, Theme.Good),
                CheckResult.Warning => (FontAwesomeIcon.ExclamationTriangle, Theme.Warning),
                _ => (FontAwesomeIcon.Times, Theme.Danger),
            };
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ui.Icon(icon, color);
            ImGui.TableNextColumn();
            Widgets.Wrapped(check.Topic, Theme.Text);
            ImGui.TableNextColumn();
            Widgets.Wrapped(check.Text, check.Result == CheckResult.Good ? Theme.Muted : (Vector4)color);
        }
    }
}
