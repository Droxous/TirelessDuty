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
    private readonly PathEditor editor = new(app, ui);

    public void Draw()
    {
        if (app.Editing is not null)
        {
            this.editor.Draw();
            return;
        }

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
        ImGui.InputTextWithHint("##search", Language.Of("Search"), ref this.search, 64);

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
            if (ImGui.Button(Language.Of(label)))
                recorder.AddHere(kind, Player.Position, args);
            ui.Tooltip(help);
            ImGui.SameLine();
        }

        Mark("Here", StepKind.Move, "Walk through this place");
        Mark("Boss", StepKind.Boss, "A boss fight starts here");
        Mark("Clear", StepKind.KillInRange, "Fight everything around here first", "20");
        Mark("Checkpoint", StepKind.Checkpoint, "Go on from here after a defeat");
        if (ImGui.Button(Language.Of("Undo")))
            recorder.Undo();

        if (ui.Button("save", FontAwesomeIcon.Save, "Save", Theme.Accent, recorder.Count > 0))
            app.FinishRecording(true);
        ImGui.SameLine();
        if (ui.Button("discard", FontAwesomeIcon.Trash, "Discard"))
            app.FinishRecording(false);
    }

    private void DrawTable()
    {
        using var table = ImRaii.Table("paths", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("On"));
        ImGui.TableSetupColumn(Language.Of("Path"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("From"));
        ImGui.TableSetupColumn(Language.Of("Used for"));
        ImGui.TableSetupColumn("##delete");
        ImGui.TableHeadersRow();

        var counts = app.Paths.All.Where(x => x.Path.IsRunnable && app.Paths.IsEnabled(x)).CountBy(x => x.Path.TerritoryId).ToDictionary();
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
            if (app.Learned.Memory.Paths.GetValueOrDefault(stored.Id) is { Steps.Count: > 0 } notes)
            {
                ImGui.SameLine();
                if (ui.IconButton("forget", FontAwesomeIcon.Lightbulb,
                    $"Learned about {notes.Steps.Count} places: {notes.Steps.Values.Count(x => x.Works != Detour.None)} with another way, {notes.Steps.Values.Count(x => x.Deaths > 0)} with defeats. Click to forget it",
                    notes.IsHopeless ? Theme.Warning : Theme.Accent))
                    app.Learned.ForgetPath(stored.Id);
            }

            if (stored.Path.Problems.Count > 0)
                ui.Tooltip(string.Join("\n", stored.Path.Problems));

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(stored.IsOwn ? "Yours" : "AutoDuty", Theme.Muted);

            ImGui.TableNextColumn();
            if (stored.Path.IsRunnable && counts.GetValueOrDefault(stored.Path.TerritoryId) > 1)
                this.DrawChoice(stored);

            ImGui.TableNextColumn();
            if (ui.IconButton("edit", FontAwesomeIcon.Edit, stored.IsOwn ? "Change it" : "Make a copy of your own and change that"))
                this.Edit(stored);
            if (stored.IsOwn)
            {
                ImGui.SameLine(0, 0);
                this.DrawDelete(stored);
            }
        }
    }

    /// <summary>Which of several paths is used, for the job of the moment or for all of them.</summary>
    private void DrawChoice(StoredPath stored)
    {
        var territory = stored.Path.TerritoryId;
        var isUsed = app.Paths.Find(territory, Player.JobId)?.Id == stored.Id;
        ImGui.SetNextItemWidth(120 * app.Scale);
        app.Config.PathChoices.TryGetValue(territory, out var choices);
        var jobs = choices?.Where(x => x.Value == stored.Id && x.Key != 0).Select(x => HistoryPage.JobName(x.Key)).ToList() ?? [];
        var isForAll = choices?.GetValueOrDefault(0u) == stored.Id;
        var label = isForAll ? "All jobs" : jobs.Count > 0 ? string.Join(", ", jobs) : isUsed ? "You, now" : "";
        using var combo = ImRaii.Combo("##for", Language.Of(label));
        if (!combo)
            return;
        var job = Player.JobId;
        if (ImGui.Selectable(Language.Of("All jobs"), isForAll))
            this.Choose(territory, 0, isForAll ? null : stored.Id);
        if (job != 0 && ImGui.Selectable(Language.Of($"Only for {HistoryPage.JobName(job)}"), choices?.GetValueOrDefault(job) == stored.Id))
            this.Choose(territory, job, choices?.GetValueOrDefault(job) == stored.Id ? null : stored.Id);
    }

    private void Choose(uint territory, uint job, string? path)
    {
        app.Paths.Choose(territory, job, path);
        app.ConfigChanged();
    }

    private void Edit(StoredPath stored)
    {
        if (stored.IsOwn)
        {
            app.Editing = (stored, new PathEdit(stored.Path));
            return;
        }

        var copy = stored.Path with { Name = $"{stored.Path.Name} (mine)" };
        try
        {
            var file = Path.Combine(app.Paths.OwnFolder, app.Paths.Save(copy));
            app.Editing = (new StoredPath(file, copy, true), new PathEdit(copy));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "The path can't be copied");
            Chat.Complain($"The path can't be copied: {e.Message}");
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
