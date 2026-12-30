using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>Everything that can be put on the list.</summary>
internal sealed class DutiesPage(App app, Widgets ui)
{
    private static readonly (DutyKind? Kind, string Name)[] Kinds =
    [
        (null, "Roulettes"), (DutyKind.Dungeon, "Dungeons"), (DutyKind.Trial, "Trials"), (DutyKind.Raid, "Raids"),
        (DutyKind.AllianceRaid, "Alliance raids"), (DutyKind.Guildhest, "Guildhests"), (DutyKind.Variant, "Variant dungeons"),
        (DutyKind.Lesson, "Hall of the Novice"), (DutyKind.Crucible, "Crucible"),
    ];

    private static readonly EntryMode[] ForDungeons = [EntryMode.Support, EntryMode.Trust, EntryMode.Squadron, EntryMode.Matched, EntryMode.Unrestricted];
    private static readonly EntryMode[] ForGroups = [EntryMode.Support, EntryMode.Matched, EntryMode.Unrestricted];


    private DutyKind? kind = DutyKind.Dungeon;
    private EntryMode mode;
    private bool isLeveling;
    private int untilLevel = 100;
    private EntryMode levelWith;
    private string search = "";
    private bool onlyPossible = true;

    // Asking the game about every duty on every frame would be a waste.
    private readonly Dictionary<PlanEntry, string?> problems = [];
    private DateTime problemsAt;

    public void Draw()
    {
        if (DateTime.UtcNow - this.problemsAt > TimeSpan.FromSeconds(2))
        {
            this.problems.Clear();
            this.problemsAt = DateTime.UtcNow;
        }

        if (ui.Chip("Leveling", null, this.isLeveling, Theme.Accent))
            this.isLeveling = true;
        foreach (var (value, name) in Kinds)
        {
            // Goes on in the next line when there is no room.
            ImGui.SameLine();
            if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(name).X + (24 * app.Scale))
                ImGui.NewLine();
            if (ui.Chip(name, null, !this.isLeveling && this.kind == value, Theme.Accent))
                (this.isLeveling, this.kind) = (false, value);
        }

        if (this.isLeveling)
        {
            this.DrawLeveling();
            return;
        }

        if (this.kind is null)
        {
            Widgets.Wrapped("Roulettes are played with real players, as the Duty Finder puts you together.", Theme.Muted);
            this.DrawTable("roulettes", app.Catalog.Roulettes.Select(x => (PlanEntry.Roulette(x.Id), x.Name, x.RequiredLevel, HasPath: false)));
            return;
        }

        var options = this.kind switch
        {
            DutyKind.Dungeon => ForDungeons,
            DutyKind.Variant => [EntryMode.Variant],
            DutyKind.Lesson => [EntryMode.Lesson],
            DutyKind.Crucible => [EntryMode.Crucible],
            _ => ForGroups,
        };
        if (!options.Contains(this.mode))
            this.mode = options[0];
        foreach (var option in options.Length > 1 ? options : [])
        {
            if (option != options[0])
                ImGui.SameLine();
            if (ImGui.RadioButton(RunPage.ModeName(option), this.mode == option))
                this.mode = option;
            ui.Tooltip(option switch
            {
                EntryMode.Support => "With the game's NPCs. Nobody else is affected, so it is the best way to start.",
                EntryMode.Trust => "With the Scions, who gain levels on the way. Who comes along is up to you, under Settings.",
                EntryMode.Squadron => "With your Grand Company squadron.",
                EntryMode.Matched => "With other players, through the Duty Finder.",
                _ => "At your full level, alone or with your own party.",
            });
        }

        ImGui.SetNextItemWidth(240 * app.Scale);
        ImGui.InputTextWithHint("##search", "Search", ref this.search, 64);
        ImGui.SameLine();
        ui.Toggle("Only what works now", this.onlyPossible, x => this.onlyPossible = x);
        this.DrawTable("duties", app.Catalog.Duties
            .Where(x => x.Kind == this.kind && x.Name.Contains(this.search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(x => (PlanEntry.Duty(x.Id, this.mode), x.Name, x.RequiredLevel, app.Paths.Find(x.TerritoryId, Player.JobId) is not null)));
    }

    private void DrawLeveling()
    {
        Widgets.Wrapped("Always plays the best duty for your level that has a path, until you reach the level you want.", Theme.Muted);
        foreach (var option in (EntryMode[])[EntryMode.Support, EntryMode.Trust])
        {
            if (option == EntryMode.Trust)
                ImGui.SameLine();
            if (ImGui.RadioButton(RunPage.ModeName(option), this.levelWith == option))
                this.levelWith = option;
        }

        ui.Tooltip("Trust begins at level 71. Until then Duty Support is used.");
        ui.Number("is the level to reach", this.untilLevel, Leveling.FirstLevel + 1, 100, x => this.untilLevel = x);
        var entry = PlanEntry.Leveling(this.levelWith, this.untilLevel);
        var problem = this.FindProblem(entry);
        using (ImRaii.Disabled(app.Session.IsRunning))
        {
            if (ui.Button("level", FontAwesomeIcon.Plus, "Put it on the list", Theme.Accent, filled: true))
            {
                app.Config.Plan.Add(entry);
                app.ConfigChanged();
                Svc.Notifications.AddNotification(new Dalamud.Interface.ImGuiNotification.Notification { Title = "Tireless Duty", Content = $"{app.Catalog.Name(entry)} is on the list." });
            }
        }

        if (problem is not null)
            Widgets.Wrapped(problem, Theme.Warning);
        Widgets.Wrapped("To level several jobs one after the other, add one of these for each and give it a gearset on the Run page.", Theme.Muted);
    }

    private void DrawTable(string id, IEnumerable<(PlanEntry Entry, string Name, int Level, bool HasPath)> rows)
    {
        using var table = ImRaii.Table(id, 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Level");
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("How it is played");
        ImGui.TableSetupColumn("##add");
        ImGui.TableHeadersRow();

        foreach (var (entry, name, level, hasPath) in rows)
        {
            var problem = this.FindProblem(entry);
            if (entry is { IsRoulette: false } && this.onlyPossible && problem is not null)
                continue;

            using var row = ImRaii.PushId((int)entry.Id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(level.ToString(), Theme.Muted);
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(name, problem is null ? Theme.Text : Theme.Faint);
            if (problem is not null)
                ui.Tooltip(problem);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            var (text, color) = this.Describe(entry, hasPath);
            Widgets.Text(text, color);

            ImGui.TableNextColumn();
            var count = app.Config.Plan.Count(x => x.Id == entry.Id && x.IsRoulette == entry.IsRoulette && x.Mode == entry.Mode);
            using (ImRaii.Disabled(app.Session.IsRunning))
            {
                if (ui.IconButton("add", count > 0 ? FontAwesomeIcon.Check : FontAwesomeIcon.Plus, count > 0 ? "On the list. Click to take it off" : "Put it on the list", count > 0 ? Theme.Accent : null))
                {
                    if (count > 0)
                        app.Config.Plan.RemoveAll(x => x.Id == entry.Id && x.IsRoulette == entry.IsRoulette && x.Mode == entry.Mode);
                    else
                        app.Config.Plan.Add(entry);
                    app.ConfigChanged();
                }
            }
        }
    }

    private (string Text, Vector4 Color) Describe(PlanEntry entry, bool hasPath)
    {
        if (entry.IsRoulette)
            return Catalog.HasBonus((byte)entry.Id) ? ("bonus available", Theme.Good) : ("bonus earned", Theme.Muted);
        if (app.Catalog.Duty(entry.Id) is not { } duty)
            return ("", Theme.Muted);
        if (duty.Kind == DutyKind.Crucible)
            return ("plays the board", Theme.Good);
        return DriveRules.Choose(new DriveFacts(duty.Kind, Player.Role, entry.Mode, hasPath, duty.PartySize > 1, app.Config.LeadAsTank)) switch
        {
            DriveMode.Path => ("leads along a path", Theme.Good),
            DriveMode.Follow => ("follows the party", Theme.Good),
            DriveMode.Arena => ("fights in the arena", Theme.Good),
            _ => ("you walk", Theme.Warning),
        };
    }

    private string? FindProblem(PlanEntry entry)
    {
        if (!this.problems.TryGetValue(entry, out var problem))
            this.problems[entry] = problem = app.Catalog.FindProblem(entry);
        return problem;
    }
}
