using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>What the game gives each day and week, and what is left of it.</summary>
internal sealed class WeekPage(App app, Widgets ui)
{
    /// <summary>So far above a duty that one can go alone.</summary>
    private const int AloneAbove = 20;

    private sealed record Seen(DateTime At, int Bonuses, int Roulettes, (int Have, int Most) Tomestones, int Deliveries, int Tribes, bool HasJournal, int Stickers,
        List<WonderTask> Wonders, List<(string Name, string Description, bool IsDone)> Challenges, string? Next);

    // Asking the game for all of it on every frame would be a waste.
    private Seen? seen;

    public void Draw()
    {
        var now = DateTime.UtcNow;
        if (this.seen is null || now - this.seen.At > TimeSpan.FromSeconds(3))
            this.seen = this.Look(now);
        ui.Heading("This week", $"The day ends in {Left(Resets.NextDaily(now) - now)}, the week in {Left(Resets.NextWeekly(now) - now)}.");
        Widgets.Wrapped(this.seen.Next is null ? "Everything here is done." : $"Next: {this.seen.Next}", Theme.Accent);

        ui.SectionTitle("Today");
        if (this.Row("roulettes", "Roulettes with a bonus", this.seen.Roulettes - this.seen.Bonuses, this.seen.Roulettes, this.seen.Bonuses > 0 ? "Put them on the list" : null) && app.AddDailyRoulettes() == 0)
            Chat.Say("They are on the list already.");
        this.Row("tribes", "Tribal quests", Week.TribalQuestsEach - this.seen.Tribes, Week.TribalQuestsEach);

        ui.SectionTitle("This week");
        if (this.seen.Tomestones.Most > 0 &&
            this.Row("tomestones", "Limited tomestones", this.seen.Tomestones.Have, this.seen.Tomestones.Most, this.seen.Tomestones.Have < this.seen.Tomestones.Most ? "Put them on the list" : null))
            this.Add(PlanEntry.Weekly());
        this.Row("deliveries", "Custom deliveries", Week.DeliveriesEach - this.seen.Deliveries, Week.DeliveriesEach);
        this.Row("challenges", "Challenge log", this.seen.Challenges.Count(x => x.IsDone), this.seen.Challenges.Count);
        if (ImGui.CollapsingHeader(Language.Of("What is left of the challenge log")))
        {
            foreach (var (name, description, _) in this.seen.Challenges.Where(x => !x.IsDone))
            {
                Widgets.Text(name, Theme.Text);
                ui.Tooltip(description);
            }
        }

        ui.SectionTitle("Wondrous Tails");
        if (!this.seen.HasJournal)
        {
            Widgets.Wrapped("You have no journal for this week. Khloe in Idyllshire gives you one from level 60 on.", Theme.Muted);
            return;
        }

        this.Row("stickers", "Stickers", this.seen.Stickers, Week.StickersNeeded);
        this.DrawWonders();
    }

    private void DrawWonders()
    {
        using var table = ImRaii.Table("wonders", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;
        ImGui.TableSetupColumn(Language.Of("name"), ImGuiTableColumnFlags.WidthStretch);
        foreach (var (index, task) in this.seen!.Wonders.Index())
        {
            using var id = ImRaii.PushId(index);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(task.Text, task.IsDone ? Theme.Muted : Theme.Text);
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(task.IsDone ? "done" : "", Theme.Good);
            ImGui.TableNextColumn();
            if (!task.IsDone && this.EntryFor(task) is { } entry && ui.IconButton("add", FontAwesomeIcon.Plus, $"Put it on the list: {RunPage.ModeName(entry.Mode)}", enabled: !app.Session.IsRunning))
                this.Add(entry);
        }
    }

    /// <summary>Alone when that is easy, then with NPCs, and with strangers only when nothing else works.</summary>
    private PlanEntry? EntryFor(WonderTask task)
    {
        if (app.Catalog.Duty(task.Duty) is not { } duty)
            return null;
        var mode = duty.AllowsUnrestricted && Player.Level >= duty.RequiredLevel + AloneAbove && (duty.Kind == DutyKind.Trial || app.Paths.Find(duty.TerritoryId, Player.JobId) is not null)
            ? EntryMode.Unrestricted : duty.HasSupport ? EntryMode.Support : EntryMode.Matched;
        var entry = PlanEntry.Duty(duty.Id, mode);
        return app.Catalog.FindProblem(entry) is null ? entry : null;
    }

    private Seen Look(DateTime now)
    {
        var roulettes = app.Catalog.Roulettes.Where(x => app.Catalog.FindProblem(PlanEntry.Roulette(x.Id)) is null).ToList();
        var bonuses = roulettes.Count(x => Catalog.HasBonus(x.Id));
        var tomestones = Player.WeeklyTomestones;
        var wonders = Week.HasJournal ? Week.Wonders(app.Catalog) : [];
        var deliveries = Week.DeliveriesLeft;
        // What runs out first, and gives the most for the time, comes first.
        var next = bonuses > 0 ? $"{bonuses} roulettes still have a bonus today." :
            tomestones.Have < tomestones.Most ? $"{tomestones.Most - tomestones.Have} limited tomestones are left for this week." :
            Week.HasJournal && Week.Stickers + wonders.Count(x => x.HasSticker) < Week.StickersNeeded ? "Wondrous Tails needs more duties." :
            deliveries > 0 ? $"{deliveries} custom deliveries are left." : null;
        return new Seen(now, bonuses, roulettes.Count, tomestones, deliveries, Week.TribalQuestsLeft, Week.HasJournal, Week.Stickers, wonders, Week.Challenges(), next);
    }

    /// <summary>Returns whether its button was pressed.</summary>
    private bool Row(string id, string name, int done, int most, string? button = null)
    {
        using var scope = ImRaii.PushId(id);
        ImGui.AlignTextToFramePadding();
        Widgets.Text(name, Theme.Text);
        ImGui.SameLine(220 * app.Scale);
        Widgets.Text($"{done} of {most}", done >= most ? Theme.Good : Theme.Muted);
        if (button is null)
            return false;
        ImGui.SameLine(330 * app.Scale);
        return ui.Button("add", FontAwesomeIcon.Plus, button, enabled: !app.Session.IsRunning);
    }

    private void Add(PlanEntry entry)
    {
        if (app.Config.Plan.Contains(entry))
            return;
        app.Config.Plan.Add(entry);
        app.ConfigChanged();
        Messenger.Show($"{app.Catalog.Name(entry)} is on the list.");
    }

    private static string Left(TimeSpan time) => time.TotalDays >= 1 ? $"{(int)time.TotalDays} days and {time.Hours} h" : $"{time.Hours} h {time.Minutes} min";
}
