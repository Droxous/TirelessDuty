using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>Looks for a party in the game's Party Finder.</summary>
internal sealed class PartyPage
{
    private const int MostPlayers = 24;
    private const int HighestItemLevel = 9999;
    private const int LongestPause = 300;
    private const int LongestWatch = 240;

    /// <summary>The list keeps at least this height, so that the page is scrolled instead.</summary>
    private const float LeastHeight = 180;

    private static readonly PartyLanguages[] Languages = [PartyLanguages.Japanese, PartyLanguages.English, PartyLanguages.German, PartyLanguages.French];

    private readonly App app;
    private readonly Widgets ui;
    private readonly Picker duties;
    private string? problem;

    // Only compared again when something changed.
    private (IReadOnlyList<PartyListing>? Parties, PartyWish? Wish, uint Job, int ItemLevel, bool ShowsOthers) seen;
    private List<(PartyListing Party, string? Problem)> shown = [];

    public PartyPage(App app, Widgets ui)
    {
        (this.app, this.ui) = (app, ui);
        this.duties = new Picker(ui, () => app.Catalog.Duties.Where(x => x.Kind is not (DutyKind.Lesson or DutyKind.Crucible)).Select(x => (x.Id, x.Name)));
    }

    private PartySettings Settings => this.app.Config.Parties;

    private PartyWatch Watch => this.app.Parties;

    public void Draw()
    {
        this.ui.Heading("Party Finder", "Watches the game's Party Finder for a duty and tells you about a party that fits. You only join one by clicking on it here.");
        this.DrawDuty();
        if (ImGui.CollapsingHeader(Language.Of("What you want")))
            this.DrawWish();
        this.DrawWatch();
        this.Refresh();
        this.DrawParties();
    }

    private void DrawDuty()
    {
        var wish = this.Settings.Wish;
        if (wish.Duty != 0)
        {
            ImGui.AlignTextToFramePadding();
            Widgets.Text(this.duties.Name(wish.Duty), Theme.Text);
            ImGui.SameLine();
        }

        if (this.duties.Draw("duty", wish.Duty == 0 ? "Pick a duty" : "Another duty") is { } picked)
            this.Change(wish with { Duty = picked });
        if (this.app.Catalog.Duty(this.Settings.Wish.Duty) is not { } duty)
            return;

        ImGui.SameLine();
        if (this.ui.Button("recruit", FontAwesomeIcon.Bullhorn, "Recruit for it yourself", enabled: this.CanAct))
            this.Watch.Recruit(duty);
        this.ui.Tooltip("Opens the game's window for recruiting with your wishes filled in, as far as they belong there. You press its button yourself.");
    }

    private void DrawWish()
    {
        var wish = this.Settings.Wish;
        var width = (ImGui.GetContentRegionAvail().X - (2 * ImGui.GetStyle().ItemSpacing.X)) / 3;
        this.ui.EnumCombo("##seat", wish.Seat, x => x switch
        {
            SeatWish.MyJob => "A free slot for your job",
            SeatWish.MyRole => "A free slot for your role",
            _ => "Any free slot",
        }, x => this.Change(wish with { Seat = x }), width);
        ImGui.SameLine();
        this.ui.EnumCombo("##sync", wish.Sync, x => x switch
        {
            PartySync.Unrestricted => "Only unrestricted parties",
            PartySync.Restricted => "No unrestricted parties",
            _ => "Unrestricted or not",
        }, x => this.Change(wish with { Sync = x }), width);
        ImGui.SameLine();
        this.ui.EnumCombo("##loot", wish.Loot, x => x switch
        {
            PartyLoot.Normal => "Normal loot rules",
            PartyLoot.GreedOnly => "Greed only",
            PartyLoot.Lootmaster => "Lootmaster",
            _ => "Any loot rule",
        }, x => this.Change(wish with { Loot = x }), width);

        this.ui.Number("or more are there", wish.LeastFilled, 1, MostPlayers, x => this.Change(wish with { LeastFilled = x }));
        ImGui.SameLine();
        this.ui.Number("or more slots are free", wish.LeastFree, 1, MostPlayers, x => this.Change(wish with { LeastFree = x }));
        this.ui.Number("is the least item level it asks for", wish.LowestItemLevel, 0, HighestItemLevel, x => this.Change(wish with { LowestItemLevel = x }), wish.LowestItemLevel == 0 ? "off" : "");
        this.ui.Number("is the most", wish.HighestItemLevel, 0, HighestItemLevel, x => this.Change(wish with { HighestItemLevel = x }), wish.HighestItemLevel == 0 ? "off" : "",
            "Parties that ask for more than you have never fit.");

        this.DrawWords("##words", "Words that are in the comment, separated by commas", wish.Words, x => wish with { Words = x });
        this.DrawWords("##badwords", "Words that aren't in it", wish.BadWords, x => wish with { BadWords = x });

        foreach (var language in Languages)
        {
            if (this.ui.Chip(language.ToString(), null, wish.Languages.HasFlag(language), Theme.Accent))
                this.Change(wish with { Languages = wish.Languages ^ language });
            this.ui.Tooltip("Without any, all are fine. The list of the game doesn't tell the language, so it is only checked when you join.");
            ImGui.SameLine();
        }

        this.ui.Toggle("Without a password", wish.WithoutPassword, x => this.Change(wish with { WithoutPassword = x }));
    }

    private void DrawWords(string id, string hint, string value, Func<string, PartyWish> change)
    {
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint(id, Language.Of(hint), ref value, 200))
            this.Change(change(value));
        this.ui.Tooltip(hint);
    }

    private void DrawWatch()
    {
        if (this.Watch.IsOn)
        {
            if (this.ui.Button("stop", FontAwesomeIcon.Stop, "Stop watching", Theme.Danger))
                this.Watch.Stop();
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            Widgets.Text($"for {this.Watch.MinutesLeft} more min", Theme.Muted);
        }
        else if (this.ui.Button("start", FontAwesomeIcon.Eye, "Watch", Theme.Accent, this.Settings.Wish.Duty != 0, filled: true))
        {
            this.problem = this.Watch.Start();
        }

        this.ui.Toggle("With a sound", this.Settings.Sound, x => this.Change(() => this.Settings.Sound = x));
        ImGui.SameLine();
        this.ui.Toggle("Also show what doesn't fit", this.Settings.ShowOthers, x => this.Change(() => this.Settings.ShowOthers = x));
        if (!this.Watch.IsOn)
        {
            this.ui.Number("seconds between two looks", this.Settings.LookEvery, PartyPace.Shortest, LongestPause, x => this.Change(() => this.Settings.LookEvery = x));
            this.ui.Number("minutes until it stops", this.Settings.StopAfter, 1, LongestWatch, x => this.Change(() => this.Settings.StopAfter = x));
        }

        if (this.Watch.WaitsForWindow)
        {
            Widgets.Wrapped("Waiting for the game's Party Finder, which has to stay open.", Theme.Warning);
            if (this.ui.Button("open", FontAwesomeIcon.WindowRestore, "Open it"))
                PartyWindows.OpenFinder();
        }
        else if (this.Watch.IsOn)
        {
            Widgets.Wrapped("Only what the game's Party Finder is set to show is watched. Pick the kind of your duty there, and leave it open.", Theme.Muted);
        }

        if ((this.problem ?? this.Watch.Result) is { Length: > 0 } text)
            Widgets.Wrapped(text, Theme.Warning);
    }

    private void Refresh()
    {
        var now = (this.Watch.Board.Parties, this.Settings.Wish, Player.JobId, Player.ItemLevel, this.Settings.ShowOthers);
        if (this.seen == now)
            return;
        this.seen = now;
        this.shown = [.. PartyMatch.Sort(this.Watch.Board.Parties.Where(x => x.Duty == this.Settings.Wish.Duty))
            .Select(x => (Party: x, Problem: this.Watch.FindProblem(x)))
            .Where(x => x.Problem is null || this.Settings.ShowOthers)
            .OrderBy(x => x.Problem is not null)];
    }

    private void DrawParties()
    {
        if (this.Watch.Board.UpdatedAt is not { } updated)
        {
            this.ui.Empty(FontAwesomeIcon.Users, this.Watch.IsOn ? "Looking" : "Nothing here yet", "The parties for your duty show up here while you watch.");
            return;
        }

        Widgets.Text($"{this.shown.Count(x => x.Problem is null)} of {this.Watch.Board.Parties.Count} parties fit, as of {updated.ToLocalTime():T}", Theme.Muted);
        if (this.shown.Count == 0)
            return;

        var size = new Vector2(0, Math.Max(ImGui.GetContentRegionAvail().Y, LeastHeight * this.app.Scale));
        using var table = ImRaii.Table("parties", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, size);
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Players"));
        ImGui.TableSetupColumn(Language.Of("Leader and comment"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("Rules"));
        ImGui.TableSetupColumn(Language.Of("Left"));
        ImGui.TableSetupColumn("##join");
        ImGui.TableHeadersRow();
        foreach (var (party, reason) in this.shown)
            this.DrawParty(party, reason);
    }

    private void DrawParty(PartyListing party, string? reason)
    {
        using var row = ImRaii.PushId(party.Id.ToString());
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        Widgets.Text($"{party.Filled} of {party.Slots}", reason is null ? Theme.Good : Theme.Faint);

        ImGui.TableNextColumn();
        Widgets.Said(party.Leader, reason is null ? Theme.Text : Theme.Faint);
        if (party.Comment.Length > 0)
            Widgets.Said(party.Comment, Theme.Muted);
        if (reason is not null)
            Widgets.Wrapped(reason, Theme.Warning);

        ImGui.TableNextColumn();
        foreach (var rule in Rules(party))
            Widgets.Text(rule, Theme.Muted);

        ImGui.TableNextColumn();
        Widgets.Text($"{Math.Max(0, (int)(party.EndsAt - DateTime.UtcNow).TotalMinutes)} min", Theme.Muted);

        ImGui.TableNextColumn();
        if (reason is not null)
            return;
        if (this.ui.Button("join", FontAwesomeIcon.SignInAlt, "Join", Theme.Accent, this.CanAct))
        {
            this.problem = null;
            this.Watch.Join(party);
        }

        this.ui.Tooltip(this.app.Session.IsRunning ? "Stop what is running first." :
            "Opens this party in the game and joins it. When something is odd about it, the last click there is left to you.");
    }

    private static IEnumerable<string> Rules(PartyListing party)
    {
        if (party.ItemLevel > 0)
            yield return $"item level {party.ItemLevel}";
        if (party.IsUnrestricted)
            yield return "unrestricted";
        if (party.Loot is PartyLoot.GreedOnly or PartyLoot.Lootmaster)
            yield return party.Loot == PartyLoot.GreedOnly ? "greed only" : "lootmaster";
        if (party.EachJobOnce)
            yield return "each job once";
        if (party.HasPassword)
            yield return "password";
    }

    private bool CanAct => !this.Watch.IsBusy && !this.app.Session.IsRunning && !Player.InDuty;

    private void Change(PartyWish wish) => this.Change(() => this.Settings.Wish = wish);

    private void Change(Action change)
    {
        change();
        this.problem = null;
        this.app.ConfigChanged();
    }
}
