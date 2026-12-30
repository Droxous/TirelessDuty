using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>What the player wants to have in the end. The list follows from that.</summary>
internal sealed class GoalsPage
{
    private static readonly EntryMode[] Modes = [EntryMode.Support, EntryMode.Trust, EntryMode.Unrestricted, EntryMode.Matched];

    private readonly App app;
    private readonly Widgets ui;
    private readonly Picker items;
    private readonly Picker duties;
    private int level = 100;
    private bool allJobs = true;
    private bool oneByOne;
    private uint item;
    private int count = 1;
    private uint duty;
    private EntryMode mode = EntryMode.Unrestricted;
    private bool wholeSet;
    private string? problem;

    // Going through the whole history on every frame would be a waste.
    private (string Levels, string Tomestones, DateTime At) forecast = ("", "", default);
    private (int Runs, LevelRates Rates)? rates;

    public GoalsPage(App app, Widgets ui)
    {
        (this.app, this.ui) = (app, ui);
        this.items = new Picker(ui, () => Svc.Data.GetExcelSheet<Item>().Select(x => (x.RowId, x.Name.ExtractText())));
        this.duties = new Picker(ui, () => app.Catalog.Duties.Where(x => x.Kind is DutyKind.Dungeon or DutyKind.Trial or DutyKind.Raid or DutyKind.AllianceRaid).Select(x => (x.Id, x.Name)));
    }

    public void Draw()
    {
        this.ui.Heading("Goals", "Say what you want in the end. It goes on the list, and stays there until you have it.");
        if (DateTime.UtcNow - this.forecast.At > TimeSpan.FromSeconds(3))
            this.forecast = (this.ForecastLevels(), this.ForecastTomestones(), DateTime.UtcNow);
        using var disabled = ImRaii.Disabled(this.app.Session.IsRunning);
        this.DrawLevels();
        this.DrawTomestones();
        this.DrawItem();
        if (this.problem is not null)
            Widgets.Wrapped(this.problem, Theme.Warning);
    }

    private void DrawLevels()
    {
        this.ui.SectionTitle("Levels");
        this.ui.Number("is the level to reach", this.level, Leveling.FirstLevel + 1, 100, x => this.level = x);
        this.ui.Toggle("With all jobs", this.allJobs, x => this.allJobs = x, "All that have a gearset and at least level 15. Off: only the job you have now.");
        if (this.allJobs)
            this.ui.Toggle("One job after the other", this.oneByOne, x => this.oneByOne = x, "Off: always the lowest one, so that all grow together.");
        Widgets.Text(this.forecast.Levels, Theme.Muted);
        if (this.ui.Button("levels", FontAwesomeIcon.Plus, "Put it on the list", Theme.Accent))
        {
            this.Add(PlanEntry.Leveling(EntryMode.Support, this.level) with
            {
                AllJobs = this.allJobs, Order = this.oneByOne ? JobOrder.HighestFirst : JobOrder.LowestFirst, Gearset = this.allJobs ? 0 : Math.Max(Gearsets.Current, 0),
            });
        }
    }

    private void DrawTomestones()
    {
        this.ui.SectionTitle("This week's tomestones", "Plays the dungeon with Duty Support that gives them the fastest, until there are no more this week. The first runs find out which one that is.");
        Widgets.Text(this.forecast.Tomestones, Theme.Muted);
        if (this.ui.Button("tomestones", FontAwesomeIcon.Plus, "Put it on the list", Theme.Accent, Player.WeeklyTomestones is { Most: > 0 } week && week.Have < week.Most))
            this.Add(PlanEntry.Weekly());
    }

    private void DrawItem()
    {
        this.ui.SectionTitle("Something that drops", "A mount, a minion, a card, a piece of glamour: plays a duty until you have it.");
        this.ui.Toggle("Everything that can be collected there", this.wholeSet, x => this.wholeSet = x, "Goes on until GlamourLog says that you have all glamour from this duty.");
        if (!this.wholeSet)
        {
            if (this.items.Draw("item", this.item == 0 ? "Pick what you want" : this.items.Name(this.item)) is { } picked)
            {
                this.item = picked;
                // Where it dropped before is the best guess.
                this.duty = this.app.Learned.Memory.SourcesOf(picked).FirstOrDefault(this.duty);
            }

            if (this.item != 0 && Collection.Has(this.item))
                Widgets.Text("You have that already.", Theme.Good);
            this.ui.Number("of them", this.count, 1, 9999, x => this.count = x);
        }

        if (this.duties.Draw("duty", this.duty == 0 ? "Pick the duty" : this.duties.Name(this.duty)) is { } chosen)
            this.duty = chosen;
        this.ui.Tooltip("The game doesn't tell plugins what drops where. What you found in a duty with Tireless Duty is remembered and suggested here.");
        foreach (var option in Modes)
        {
            if (option != Modes[0])
                ImGui.SameLine();
            if (ImGui.RadioButton(Language.Of(RunPage.ModeName(option)), this.mode == option))
                this.mode = option;
        }

        if (!this.wholeSet && this.item != 0 && this.duty != 0)
        {
            var (found, runs) = GoalForecast.Chance(this.duty, this.item, this.app.Learned.Memory, this.app.History.Runs);
            Widgets.Text(runs == 0 ? "You haven't played this duty with Tireless Duty yet." : $"Found {found} times in {runs} runs so far.", Theme.Muted);
        }

        if (this.ui.Button("drop", FontAwesomeIcon.Plus, "Put it on the list", Theme.Accent, this.duty != 0 && (this.wholeSet || this.item != 0 && !Collection.Has(this.item))))
        {
            var entry = PlanEntry.Duty(this.duty, this.mode) with { UntilCollected = this.wholeSet, UntilItem = this.wholeSet ? 0 : this.item, UntilCount = this.wholeSet ? 0 : this.count };
            this.problem = this.app.Catalog.FindProblem(entry);
            if (this.problem is null)
                this.Add(entry);
        }
    }

    private void Add(PlanEntry entry)
    {
        this.problem = null;
        if (!this.app.Config.Plan.Contains(entry))
            this.app.Config.Plan.Add(entry);
        this.app.ConfigChanged();
        Messenger.Show($"{this.app.Catalog.Name(entry)} is on the list.");
    }

    private string ForecastLevels()
    {
        var levels = Svc.Data.GetExcelSheet<ParamGrow>();
        var until = Math.Min(this.level, Player.MostLevel);
        var jobs = this.allJobs
            ? Gearsets.Sets().Where(x => JobGroups.RoleOf(x.Job) != JobRole.None && !JobGroups.IsLimited(x.Job) && x.Level >= Leveling.FirstLevel).DistinctBy(x => x.Job).Select(x => (x.Job, x.Level)).ToList()
            : [(Job: Player.JobId, Player.Level)];
        var history = this.app.History.Runs;
        if (this.rates?.Runs != history.Count)
            this.rates = (history.Count, new LevelRates(history));
        var time = TimeSpan.Zero;
        var open = jobs.Where(x => x.Level < until).ToList();
        if (open.Count == 0)
            return "Already reached.";
        foreach (var (job, at) in open)
        {
            var have = Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(job) is { } row ? Svc.PlayerState.GetClassJobExperience(row) : 0;
            if (this.rates.Value.Rates.TimeFor(at, have, until, x => levels.GetRowOrDefault((uint)x)?.ExpToNext ?? 0) is not { } more)
                return $"{open.Count} jobs to go. How long that takes is known after the first runs.";
            time += more;
        }

        return $"{open.Count} jobs to go, about {Length(time)} with what your runs gave so far.";
    }

    private string ForecastTomestones()
    {
        if (Player.WeeklyTomestones is not { Most: > 0 } week)
            return "There are none for you yet.";
        var left = week.Most - week.Have;
        if (left <= 0)
            return $"All {week.Most} are earned.";
        return GoalForecast.Tomestones(left, DateTime.UtcNow, this.app.History.Runs) is { } time ? $"{left} are left, about {Length(time)}." : $"{left} are left.";
    }

    private static string Length(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{Math.Max(time.Minutes, 1)} min";
}
