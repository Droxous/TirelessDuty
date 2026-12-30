using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

internal sealed class PathsPage(App app, Widgets ui)
{
    private string search = "";
    private string? deleting;

    public void Draw()
    {
        ui.Heading("Paths", "A path is the way through a dungeon. Tireless Duty learns them while it follows a party, reads those of an installed AutoDuty, and you can record your own.");
        this.DrawRecorder();

        var paths = app.Paths;
        if (ui.Button("reload", FontAwesomeIcon.Sync, "Read again", enabled: !paths.IsLoading))
            paths.Reload();
        ImGui.SameLine();
        if (ui.Button("folder", FontAwesomeIcon.FolderOpen, "Open my folder"))
            Util.OpenLink(paths.OwnFolder);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220 * app.Scale);
        ImGui.InputTextWithHint("##search", "Search", ref this.search, 64);

        var runnable = paths.All.Count(x => x.Path.IsRunnable);
        Widgets.Text($"{runnable} can be used, {paths.All.Count - runnable} need something that Tireless Duty can't do" + (paths.Unreadable > 0 ? $", {paths.Unreadable} can't be read" : ""), Theme.Muted);
        this.DrawTable();
    }

    private void DrawRecorder()
    {
        if (app.Recorder is not { } recorder)
        {
            var known = Player.InDuty && app.Catalog.Duty(Player.CurrentDuty) is not null;
            if (ui.Button("record", FontAwesomeIcon.Circle, "Record this duty", Theme.Danger, known))
                app.StartRecording();
            ui.Tooltip(known ? "Writes down the way while you play" : "Enter a duty first");
            return;
        }

        Widgets.Text($"Recording: {recorder.Count} steps, {recorder.Bosses} bosses", Theme.Danger);
        void Mark(string label, StepKind kind, string help, params string[] args)
        {
            if (ImGui.Button(label))
                recorder.AddHere(kind, Player.Position, args);
            ui.Tooltip(help);
            ImGui.SameLine();
        }

        Mark("Here", StepKind.Move, "Walk through this place");
        Mark("Boss", StepKind.Boss, "A boss fight starts here");
        Mark("Clear", StepKind.KillInRange, "Fight everything around here first", "20");
        Mark("Checkpoint", StepKind.Checkpoint, "Go on from here after a defeat");
        if (ImGui.Button("Undo"))
            recorder.Undo();

        if (ui.Button("save", FontAwesomeIcon.Save, "Save", Theme.Accent, recorder.Count > 0))
            app.FinishRecording(true);
        ImGui.SameLine();
        if (ui.Button("discard", FontAwesomeIcon.Trash, "Discard"))
            app.FinishRecording(false);
    }

    private void DrawTable()
    {
        using var table = ImRaii.Table("paths", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("On");
        ImGui.TableSetupColumn("Path", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("From");
        ImGui.TableSetupColumn("##delete");
        ImGui.TableHeadersRow();

        foreach (var stored in app.Paths.All)
        {
            var duty = app.Catalog.DutyIn(stored.Path.TerritoryId)?.Name;
            var name = duty is null || stored.Path.Name.Contains(duty, StringComparison.OrdinalIgnoreCase) ? stored.Path.Name : $"{duty}: {stored.Path.Name}";
            if (!name.Contains(this.search.Trim(), StringComparison.CurrentCultureIgnoreCase))
                continue;

            using var id = ImRaii.PushId(stored.File);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var enabled = stored.Path.IsRunnable && app.Paths.IsEnabled(stored);
            using (ImRaii.Disabled(!stored.Path.IsRunnable))
            {
                if (ImGui.Checkbox("##on", ref enabled))
                {
                    if (enabled)
                        app.Config.DisabledPaths.Remove(stored.Id);
                    else
                        app.Config.DisabledPaths.Add(stored.Id);
                    app.ConfigChanged();
                }
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(name, stored.Path.IsRunnable ? Theme.Text : Theme.Faint);
            if (stored.Path.Problems.Count > 0)
                ui.Tooltip(string.Join("\n", stored.Path.Problems));

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(stored.IsOwn ? "Yours" : "AutoDuty", Theme.Muted);

            ImGui.TableNextColumn();
            if (stored.IsOwn)
                this.DrawDelete(stored);
        }
    }

    private void DrawDelete(StoredPath stored)
    {
        // A second click, since the file is gone afterwards.
        var sure = this.deleting == stored.Id;
        if (!ui.IconButton("delete", sure ? FontAwesomeIcon.Check : FontAwesomeIcon.Trash, sure ? "Click again to delete the file" : "Delete", sure ? Theme.Danger : null))
            return;
        if (sure)
            app.Paths.Delete(stored);
        this.deleting = sure ? null : stored.Id;
    }
}
