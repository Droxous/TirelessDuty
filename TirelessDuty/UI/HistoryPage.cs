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

    public static string JobName(uint job) => Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(job)?.Abbreviation.ExtractText() ?? "";

    public void Draw()
    {
        ui.Heading("History");
        this.DrawFilters();
        this.Refresh();

        Widgets.Text($"{this.totals.Done} of {this.totals.Runs} done, {this.totals.Deaths} defeats, {Format(this.totals.Time)} in duties", Theme.Text);
        if (this.totals.Done > 0)
            Widgets.Text($"{Format(this.totals.Average)} on average, {Format(this.totals.Fastest)} at best", Theme.Muted);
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

        this.DrawTable();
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
        if (ImGui.InputTextWithHint("##search", "Search", ref search, 64))
            this.filter = this.filter with { Name = search };

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * app.Scale);
        using (var jobs = ImRaii.Combo("##job", this.filter.Job == 0 ? "Any job" : JobName(this.filter.Job)))
        {
            if (jobs)
            {
                if (ImGui.Selectable("Any job", this.filter.Job == 0))
                    this.filter = this.filter with { Job = 0 };
                foreach (var job in app.History.Runs.Select(x => x.Job).Distinct().Order())
                {
                    if (ImGui.Selectable(JobName(job), this.filter.Job == job))
                        this.filter = this.filter with { Job = job };
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(180 * app.Scale);
        using var characters = ImRaii.Combo("##character", this.filter.Character.Length == 0 ? "Any character" : this.filter.Character);
        if (!characters)
            return;
        if (ImGui.Selectable("Any character", this.filter.Character.Length == 0))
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
        var matching = app.History.Runs.Where(this.filter.Matches).ToList();
        this.totals = RunTotals.Of(matching);
        this.shown = [.. matching.AsEnumerable().Reverse().Take(Most)];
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
        ImGui.TableSetupColumn("When");
        ImGui.TableSetupColumn("Duty", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("With");
        ImGui.TableSetupColumn("Job");
        ImGui.TableSetupColumn("Item level");
        ImGui.TableSetupColumn("Defeats");
        ImGui.TableSetupColumn("Time");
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

    private static void Cell(string text, Vector4 color)
    {
        ImGui.TableNextColumn();
        Widgets.Text(text, color);
    }

    private static string Format(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{time.Minutes}:{time.Seconds:00} min";
}
