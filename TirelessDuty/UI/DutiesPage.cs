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
        (DutyKind.DeepDungeon, "Deep dungeons"),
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
    private bool onlyLocked;
    private bool allJobs;
    private string? questProblem;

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
            if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(Language.Of(name)).X + (24 * app.Scale))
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
            DutyKind.DeepDungeon => [EntryMode.DeepDungeon],
            _ => ForGroups,
        };
        if (!options.Contains(this.mode))
            this.mode = options[0];
        foreach (var option in options.Length > 1 ? options : [])
        {
            if (option != options[0])
                ImGui.SameLine();
            if (ImGui.RadioButton(Language.Of(RunPage.ModeName(option)), this.mode == option))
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

        if (this.kind == DutyKind.Lesson)
            this.DrawLessons();
        ImGui.SetNextItemWidth(240 * app.Scale);
        ImGui.InputTextWithHint("##search", Language.Of("Search"), ref this.search, 64);
        ImGui.SameLine();
        ui.Toggle("Only what works now", this.onlyPossible, x => (this.onlyPossible, this.onlyLocked) = (x, false));
        ImGui.SameLine();
        ui.Toggle("Only what is locked", this.onlyLocked, x => (this.onlyLocked, this.onlyPossible) = (x, false), "The lock on the right shows the quest for it.");
        this.DrawTable("duties", app.Catalog.Duties
            .Where(x => x.Kind == this.kind && x.Name.Contains(this.search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(x => (PlanEntry.Duty(x.Id, this.mode), x.Name, x.RequiredLevel, x.Kind == DutyKind.Lesson || app.Paths.Find(x.TerritoryId, Player.JobId) is not null)));
    }

    private void DrawLessons()
    {
        Widgets.Wrapped("Talks to the master, does the exercise and takes the reward. No path is needed. The three tactical ones need Tireless Boss or BossMod, and level 49.", Theme.Muted);
        using var disabled = ImRaii.Disabled(app.Session.IsRunning);
        if (ui.Button("lessonsNow", FontAwesomeIcon.Plus, "All lessons for my job"))
            this.AddLessons(true);
        ImGui.SameLine();
        if (ui.Button("lessonsAll", FontAwesomeIcon.Plus, "All lessons of every role"))
            this.AddLessons(false);
        ui.Tooltip("Takes one of your gearsets for each role. The jobs that came with Stormblood and later only have the tactical lessons.");
    }

    private void AddLessons(bool onlyNow)
    {
        var plan = app.Catalog.LessonPlan(onlyNow).Where(x => !app.Config.Plan.Contains(x)).ToList();
        app.Config.Plan.AddRange(plan);
        app.ConfigChanged();
        Messenger.Show(plan.Count == 0 ? "There are no more lessons to add." : $"{plan.Count} lessons were put on the list.");
    }

    private void DrawLeveling()
    {
        Widgets.Wrapped("Always plays the best duty for your level that has a path, until you reach the level you want.", Theme.Muted);
        foreach (var option in (EntryMode[])[EntryMode.Support, EntryMode.Trust])
        {
            if (option == EntryMode.Trust)
                ImGui.SameLine();
            if (ImGui.RadioButton(Language.Of(RunPage.ModeName(option)), this.levelWith == option))
                this.levelWith = option;
        }

        ui.Tooltip("Trust begins at level 71. Until then Duty Support is used.");
        ui.Number("is the level to reach", this.untilLevel, Leveling.FirstLevel + 1, 100, x => this.untilLevel = x);
        ui.Toggle("With all jobs", this.allJobs, x => this.allJobs = x,
            "Changes to the gearset of the next job by itself, until all of them have the level. Only jobs with a gearset and at least level 15 count.");
        var entry = PlanEntry.Leveling(this.levelWith, this.untilLevel) with { AllJobs = this.allJobs };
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
        Widgets.Wrapped("On the Run page you can choose whether all jobs grow together or one by one. To level only some, add this once for each and give it a gearset there.", Theme.Muted);
    }

    private void DrawTable(string id, IEnumerable<(PlanEntry Entry, string Name, int Level, bool HasPath)> rows)
    {
        using var table = ImRaii.Table(id, 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Level"));
        ImGui.TableSetupColumn(Language.Of("Name"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("How it is played"));
        ImGui.TableSetupColumn("##add");
        ImGui.TableHeadersRow();

        foreach (var (entry, name, level, hasPath) in rows)
        {
            var problem = this.FindProblem(entry);
            if (entry is { IsRoulette: false } && this.onlyPossible && problem is not null)
                continue;
            var locked = entry.IsRoulette || app.Catalog.Duty(entry.Id) is not { } duty || app.Catalog.IsUnlocked(duty) ? null : duty;
            if (this.onlyLocked && !entry.IsRoulette && locked is null)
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
            var (text, color) = locked is null ? this.Describe(entry, hasPath) : ("locked", Theme.Faint);
            Widgets.Text(text, color);

            ImGui.TableNextColumn();
            if (locked is not null)
            {
                this.DrawLock(locked);
                continue;
            }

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

    /// <summary>What has to be done for a duty, and a way to have it done.</summary>
    private void DrawLock(DutyInfo duty)
    {
        if (ui.IconButton("lock", FontAwesomeIcon.Lock, "Show what opens it"))
        {
            this.questProblem = null;
            ImGui.OpenPopup("quest");
        }

        ImGui.SetNextWindowSize(ui.S(340, 0));
        using var popup = ImRaii.Popup("quest");
        if (!popup)
            return;
        if (app.Catalog.OpenerOf(duty) is not { } quest)
        {
            Widgets.Wrapped("The game doesn't say which quest opens this duty. Often it is one of the main story.", Theme.Muted);
            return;
        }

        Widgets.Text(quest.Name.ExtractText(), Theme.Text);
        Widgets.Text($"Quest of level {quest.ClassJobLevel[0]}, {quest.PlaceName.ValueNullable?.Name.ExtractText()}", Theme.Muted);
        if (quest.IssuerLocation.ValueNullable is { } place && ui.Button("map", FontAwesomeIcon.MapMarkerAlt, "Show on the map"))
            Svc.GameGui.OpenMapWithMapLink(place.Territory.RowId, place.Map.RowId, new Vector3(place.X, place.Y, place.Z));
        if (ui.Button("tireless", FontAwesomeIcon.Walking, "Let Tireless do it", Theme.Accent, !app.Session.IsRunning))
        {
            this.questProblem = app.Quests.Start(quest);
            if (this.questProblem is null)
                ImGui.CloseCurrentPopup();
        }

        if (this.questProblem is not null)
            Widgets.Wrapped(this.questProblem, Theme.Warning);
    }

    private (string Text, Vector4 Color) Describe(PlanEntry entry, bool hasPath)
    {
        if (entry.IsRoulette)
        {
            var need = app.Catalog.NeedFor((byte)entry.Id) switch
            {
                RoleNeed.Tank => ", tanks in need",
                RoleNeed.Healer => ", healers in need",
                RoleNeed.Damage => ", damage in need",
                _ => "",
            };
            return Catalog.HasBonus((byte)entry.Id) ? ($"bonus available{need}", Theme.Good) : ($"bonus earned{need}", Theme.Muted);
        }

        if (app.Catalog.Duty(entry.Id) is not { } duty)
            return ("", Theme.Muted);
        if (duty.Kind == DutyKind.Crucible)
            return ("plays the board", Theme.Good);
        if (duty.Kind == DutyKind.DeepDungeon)
            return ("clears the floors", Theme.Good);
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
