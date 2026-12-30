using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;

namespace TirelessDuty.UI;

/// <summary>All duties so far.</summary>
internal sealed class HistoryPage(App app, Widgets ui)
{
    private const int Most = 500;

    private static readonly (string Name, int Days)[] Spans = [("Everything", 0), ("Today", 1), ("7 days", 7), ("30 days", 30)];

    private RunFilter filter = new();
    private int span;
    private bool sureToClear;

    // Sums over everything are only made again when something changed.
    private (RunFilter Filter, int Count) seen;
    private List<RunRecord> shown = [];
    private RunTotals totals = RunTotals.Of([]);
    private List<(string Name, RunTotals Totals)> byDuty = [];
    private List<RunRecord> matching = [];
    private bool showsDuties;
    private bool showsWaits;
    private List<(string Name, WaitTime Time)> waits = [];

    public static string JobName(uint job) => Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(job)?.Abbreviation.ExtractText() ?? "";

    public void Draw()
    {
        ui.Heading("History");
        this.DrawFilters();
        this.Refresh();

        Widgets.Text($"{this.totals.Done} of {this.totals.Runs} done, {this.totals.Deaths} defeats, {Format(this.totals.Time)} in duties", Theme.Text);
        if (this.totals.Done > 0)
        {
            var gained = this.totals.Experience > 0 ? $", {this.totals.ExperiencePerHour:N0} experience per hour" : "";
            Widgets.Text($"{Format(this.totals.Average)} on average, {Format(this.totals.Fastest)} at best{gained}", Theme.Muted);
        }

        ui.Toggle("Write down every duty", app.Config.KeepHistory, x =>
        {
            app.Config.KeepHistory = x;
            app.ConfigChanged();
        });
        ImGui.SameLine();
        // A second click, since there is no way back.
        if (app.History.Runs.Count > 0 && ui.Button("clear", FontAwesomeIcon.Trash, this.sureToClear ? "Click again to delete everything" : "Delete everything", this.sureToClear ? Theme.Danger : null))
        {
            if (this.sureToClear)
                app.History.Clear();
            this.sureToClear = !this.sureToClear;
        }

        ImGui.SameLine();
        if (ui.Button("table", FontAwesomeIcon.Copy, "Copy as a table"))
            ImGui.SetClipboardText(RunTable.Write(this.matching));
        ui.Tooltip("Everything that is shown here, for Excel and the like. Save it as a .csv file, or paste it.");

        if (ui.Chip("Each run", null, !this.showsDuties && !this.showsWaits, Theme.Accent))
            (this.showsDuties, this.showsWaits) = (false, false);
        ImGui.SameLine();
        if (ui.Chip("Each duty", null, this.showsDuties, Theme.Accent))
            (this.showsDuties, this.showsWaits) = (true, false);
        ImGui.SameLine();
        if (ui.Chip("Queues", null, this.showsWaits, Theme.Accent))
            (this.showsDuties, this.showsWaits) = (false, true);
        ui.Tooltip("How long you waited, by role and time of the day. It takes three runs before something shows up.");
        if (this.showsWaits)
            this.DrawWaits();
        else if (this.showsDuties && this.shown.Count > 0)
            this.DrawDuties();
        else
            this.DrawTable();
    }

    private void DrawWaits()
    {
        if (this.waits.Count == 0)
        {
            ui.Empty(FontAwesomeIcon.Hourglass, "Nothing here yet", "Once you queued three times for the same duty or roulette at about the same time of the day, it shows how long that takes.");
            return;
        }

        using var table = ImRaii.Table("waits", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Duty"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("As"));
        ImGui.TableSetupColumn(Language.Of("At"));
        ImGui.TableSetupColumn(Language.Of("Average"));
        ImGui.TableSetupColumn(Language.Of("Runs"));
        ImGui.TableHeadersRow();
        foreach (var (name, time) in this.waits)
        {
            ImGui.TableNextRow();
            NameCell(name);
            Cell(RoleName(time.Role), Theme.Muted);
            Cell($"{time.From} to {time.To} o'clock", Theme.Muted);
            Cell(Format(time.Average), Theme.Text);
            Cell(time.Runs.ToString(), Theme.Muted);
        }
    }

    public static string RoleName(JobRole role) => role switch
    {
        JobRole.Tank => "Tank",
        JobRole.Healer => "Healer",
        _ => "Damage",
    };

    private void DrawDuties()
    {
        using var table = ImRaii.Table("duties", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Duty"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("Done"));
        ImGui.TableSetupColumn(Language.Of("Average"));
        ImGui.TableSetupColumn(Language.Of("Best"));
        ImGui.TableSetupColumn(Language.Of("Defeats"));
        ImGui.TableSetupColumn(Language.Of("Experience per hour"));
        ImGui.TableHeadersRow();
        foreach (var (name, sum) in this.byDuty)
        {
            ImGui.TableNextRow();
            NameCell(name);
            Cell($"{sum.Done} of {sum.Runs}", sum.Done < sum.Runs ? Theme.Warning : Theme.Muted);
            Cell(sum.Done == 0 ? "" : Format(sum.Average), Theme.Text);
            Cell(sum.Done == 0 ? "" : Format(sum.Fastest), Theme.Good);
            Cell(sum.Deaths == 0 ? "" : sum.Deaths.ToString(), Theme.Warning);
            Cell(sum.Experience == 0 ? "" : sum.ExperiencePerHour.ToString("N0"), Theme.Muted);
        }
    }

    private void DrawFilters()
    {
        for (var i = 0; i < Spans.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine();
            if (ui.Chip(Spans[i].Name, null, this.span == i, Theme.Accent))
                this.span = i;
        }

        this.filter = this.filter with { Since = Spans[this.span].Days == 0 ? default : DateTime.Today.AddDays(1 - Spans[this.span].Days).ToUniversalTime() };
        var search = this.filter.Name;
        ImGui.SetNextItemWidth(200 * app.Scale);
        if (ImGui.InputTextWithHint("##search", Language.Of("Search"), ref search, 64))
            this.filter = this.filter with { Name = search };

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * app.Scale);
        using (var jobs = ImRaii.Combo("##job", Language.Of(this.filter.Job == 0 ? "Any job" : JobName(this.filter.Job))))
        {
            if (jobs)
            {
                if (ImGui.Selectable(Language.Of("Any job"), this.filter.Job == 0))
                    this.filter = this.filter with { Job = 0 };
                foreach (var job in app.History.Runs.Select(x => x.Job).Distinct().Order())
                {
                    if (ImGui.Selectable(Language.Of(JobName(job)), this.filter.Job == job))
                        this.filter = this.filter with { Job = job };
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(180 * app.Scale);
        using var characters = ImRaii.Combo("##character", Language.Of(this.filter.Character.Length == 0 ? "Any character" : this.filter.Character));
        if (!characters)
            return;
        if (ImGui.Selectable(Language.Of("Any character"), this.filter.Character.Length == 0))
            this.filter = this.filter with { Character = "" };
        foreach (var name in app.History.Runs.Select(x => x.Character).Where(x => x.Length > 0).Distinct().Order())
        {
            if (ImGui.Selectable(name, this.filter.Character == name))
                this.filter = this.filter with { Character = name };
        }
    }

    private void Refresh()
    {
        if (this.seen == (this.filter, app.History.Runs.Count))
            return;
        this.seen = (this.filter, app.History.Runs.Count);
        this.matching = app.History.Runs.Where(this.filter.Matches).ToList();
        this.totals = RunTotals.Of(this.matching);
        this.byDuty = RunTotals.ByDuty(this.matching);
        this.waits =
        [
            .. this.matching.Where(x => x.Mode == EntryMode.Matched).Select(x => (IsRoulette: x.Roulette > 0, Id: x.Roulette > 0 ? x.Roulette : x.Duty)).Distinct()
                .SelectMany(x => WaitTimes.Of(this.matching, x.IsRoulette, x.Id, TimeZoneInfo.Local)
                    .Select(y => ((x.IsRoulette ? app.Catalog.Roulette(x.Id)?.Name : app.Catalog.Duty(x.Id)?.Name) ?? "", y))),
        ];
        this.shown = [.. this.matching.AsEnumerable().Reverse().Take(Most)];
    }

    private void DrawTable()
    {
        if (this.shown.Count == 0)
        {
            ui.Empty(FontAwesomeIcon.History, "Nothing here yet", "Every duty that Tireless Duty plays shows up here.");
            return;
        }

        using var table = ImRaii.Table("history", 7, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("When"));
        ImGui.TableSetupColumn(Language.Of("Duty"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("With"));
        ImGui.TableSetupColumn(Language.Of("Job"));
        ImGui.TableSetupColumn(Language.Of("Item level"));
        ImGui.TableSetupColumn(Language.Of("Defeats"));
        ImGui.TableSetupColumn(Language.Of("Time"));
        ImGui.TableHeadersRow();
        foreach (var run in this.shown)
        {
            ImGui.TableNextRow();
            Cell(run.At.ToLocalTime().ToString("g"), Theme.Muted);
            Cell(run.Success ? run.Name : $"{run.Name} (not finished)", run.Success ? Theme.Text : Theme.Warning);
            Cell(RunPage.ModeName(run.Mode), Theme.Muted);
            Cell($"{JobName(run.Job)} {run.Level}", Theme.Muted);
            Cell(run.ItemLevel.ToString(), Theme.Muted);
            Cell(run.Deaths == 0 ? "" : run.Deaths.ToString(), Theme.Warning);
            Cell(Format(TimeSpan.FromSeconds(run.Seconds)), Theme.Text);
        }
    }

    /// <summary>The game's own name of a duty.</summary>
    private static void NameCell(string name)
    {
        ImGui.TableNextColumn();
        Widgets.Said(name, Theme.Text);
    }

    private static void Cell(string text, Vector4 color)
    {
        ImGui.TableNextColumn();
        Widgets.Text(text, color);
    }

    private static string Format(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{time.Minutes}:{time.Seconds:00} min";
}
