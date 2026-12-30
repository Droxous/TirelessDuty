using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.UI;

namespace TirelessDuty.Crucible;

/// <summary>The settings of the Crucible.</summary>
internal sealed class CruciblePanel(App app, Widgets ui)
{
    private const float ComboWidth = 280;
    private const float ListHeight = 300;

    private string familiarSearch = "";
    private string itemSearch = "";
    private string listName = "";
    private string? deleting;

    private CrucibleSettings Settings => app.Config.Crucible;

    private CrucibleCollection Collection => this.Settings.CollectionOf(Svc.PlayerState.ContentId);

    public void Draw()
    {
        ui.SectionTitle("List", "Stars, blocked items and your own team belong to a list. Each entry on the Run page can use another one.");
        this.DrawLists();

        ui.SectionTitle("Team", "Who comes along to the Crucible of the Unbroken.");
        this.DrawTeam();
        this.DrawFamiliars();

        ui.SectionTitle("On the board");
        this.Toggle("Show a map of the board", app.Config.Crucible.ShowBoard, x => app.Config.Crucible.ShowBoard = x);
        this.DrawBoard();

        ui.SectionTitle("Items", "The star puts something first in the chest, the loot and the shop. What is blocked is never taken, bought or used, and sold in the shop.");
        this.DrawItems();
    }

    private void Toggle(string label, bool value, Action<bool> set, string? help = null) => ui.Toggle(label, value, x =>
    {
        set(x);
        app.ConfigChanged();
    }, help);

    private void Number(string label, int value, int min, int max, Action<int> set, string? help = null) => ui.Number(label, value, min, max, x =>
    {
        set(x);
        app.ConfigChanged();
    }, "", help);

    private void Combo<T>(string id, T value, Func<T, string> name, Action<T> set)
        where T : struct, Enum => ui.EnumCombo(id, value, name, x =>
    {
        set(x);
        app.ConfigChanged();
    }, ComboWidth * app.Scale);

    private void DrawLists()
    {
        using var disabled = ImRaii.Disabled(app.Session.IsRunning);
        foreach (var name in this.Settings.ListNames.ToList())
        {
            using var id = ImRaii.PushId(name);
            if (ImGui.RadioButton(name, name == this.Settings.List) && this.Settings.Use(name))
                app.ConfigChanged();
            if (name == this.Settings.List)
                continue;
            ImGui.SameLine();
            var sure = this.deleting == name;
            if (!ui.IconButton("delete", sure ? FontAwesomeIcon.Check : FontAwesomeIcon.Trash, sure ? "Click again to delete it" : "Delete", sure ? Theme.Danger : null))
                continue;
            if (sure)
                this.Settings.DeleteList(name);
            this.deleting = sure ? null : name;
            app.ConfigChanged();
        }

        ImGui.SetNextItemWidth(200 * app.Scale);
        ImGui.InputTextWithHint("##listName", Language.Of("Name of a new list"), ref this.listName, 40);
        ImGui.SameLine();
        var wanted = this.listName.Trim();
        if (!ui.Button("copyList", FontAwesomeIcon.Copy, "Copy the one in use", enabled: wanted.Length > 0 && !this.Settings.ListNames.Contains(wanted)))
            return;
        this.Settings.CopyList(wanted);
        this.listName = "";
        app.ConfigChanged();
    }

    private void DrawTeam()
    {
        this.Combo("##team", this.Settings.Team, x => x switch
        {
            CrucibleTeamChoice.Strongest => "The highest ranks",
            CrucibleTeamChoice.Leveling => "The lowest ranks, to level them",
            _ => "The ones I pick below",
        }, x => this.Settings.Team = x);

        if (this.Settings.Team == CrucibleTeamChoice.Leveling)
        {
            this.Combo("##leveling", this.Settings.Leveling, x => x switch
            {
                CrucibleLeveling.WholeTeam => "As many as the board allows",
                CrucibleLeveling.ThreeFewer => "Three fewer than the board allows",
                CrucibleLeveling.OnlyThree => "Only three",
                _ => "The three highest, and the lowest to fill up",
            }, x => this.Settings.Leveling = x);
            Widgets.Wrapped("A smaller team shares the experience among fewer.", Theme.Muted);
        }
        else if (this.Settings.Team == CrucibleTeamChoice.Strongest)
        {
            this.Number("familiars at most", this.Settings.MostFamiliars, CrucibleTeams.Fighters, CrucibleTeams.Largest, x => this.Settings.MostFamiliars = x);
        }

        this.DrawFamily();
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Language.Of("Degree"));
        ImGui.SameLine();
        this.Combo("##degree", this.Settings.Degree, x => x == CrucibleDegree.Standard ? "Standard" : $"{x} degree", x => this.Settings.Degree = x);
        ui.Tooltip("Only counts once the game lets you choose it.");
    }

    private void DrawFamily()
    {
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using var combo = ImRaii.Combo("##family", Language.Of(Name(this.Settings.Family)));
        if (!combo)
            return;
        foreach (var family in CrucibleSheets.Familiars.Values.Select(x => x.Family).Where(x => x > 0).Distinct().Order().Prepend(0))
        {
            if (!ImGui.Selectable(Language.Of(Name(family)), family == this.Settings.Family))
                continue;
            this.Settings.Family = family;
            app.ConfigChanged();
        }

        static string Name(int family) => family == 0 ? "Any family" : $"Only the family {CrucibleSheets.FamilyName(family)}";
    }

    private void DrawFamiliars()
    {
        var picks = this.Settings.Team == CrucibleTeamChoice.Own;
        Search("##familiarSearch", "Search familiars", ref this.familiarSearch);
        ImGui.SameLine();
        if (ui.Button("readAgain", FontAwesomeIcon.Sync, "Read the ranks again"))
        {
            this.Collection.Familiars.Clear();
            app.ConfigChanged();
        }

        ui.Tooltip("They are read from the bestiary on the way to the next board. Afterwards only those who were on a board are read again.");

        var owned = CrucibleSheets.Owned();
        var ranks = this.Collection.Familiars.ToDictionary(x => x.Number, x => x.Rank);
        if (picks)
            Widgets.Text($"{this.Settings.OwnTeam.Count} picked", Theme.Muted);

        using var table = ImRaii.Table("familiars", 4, ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg, new Vector2(0, ListHeight * app.Scale));
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Familiar"), ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn(Language.Of("Family"), ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn(Language.Of("Rank"), ImGuiTableColumnFlags.WidthFixed, 60 * app.Scale);
        ImGui.TableSetupColumn("##marks", ImGuiTableColumnFlags.WidthFixed, 130 * app.Scale);
        ImGui.TableHeadersRow();

        foreach (var (number, (name, family)) in CrucibleSheets.Familiars
                     .Where(x => x.Value.Name.Contains(this.familiarSearch, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(x => CrucibleTeams.PlaceIn(this.Settings.FavoriteFamiliars, x.Key)).ThenBy(x => x.Key))
        {
            var isMissing = owned?.Contains(number) == false;
            using var id = ImRaii.PushId((int)number);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(name, isMissing ? Theme.Faint : Theme.Text);
            if (isMissing)
                ui.Tooltip("You don't have it yet.");
            ImGui.TableNextColumn();
            Widgets.Text(CrucibleSheets.FamilyName(family), Theme.Muted);
            ImGui.TableNextColumn();
            Widgets.Text(ranks.TryGetValue(number, out var rank) ? $"{rank}" : "?", Theme.Muted);
            ImGui.TableNextColumn();
            if (picks)
            {
                this.Mark("pick", FontAwesomeIcon.Check, "In my team", this.Settings.OwnTeam, number, Theme.Good);
                ImGui.SameLine();
            }

            this.Mark("favorite", FontAwesomeIcon.Star, "Comes first among those with the same rank", this.Settings.FavoriteFamiliars, number, Theme.Accent);
            ImGui.SameLine();
            if (!picks)
            {
                this.Mark("avoid", FontAwesomeIcon.Ban, "Never comes along", this.Settings.AvoidedFamiliars, number, Theme.Danger);
                ImGui.SameLine();
            }

            this.Mark("spare", FontAwesomeIcon.Bed, "Only fights when there aren't enough others", this.Settings.SparedFamiliars, number, Theme.Warning);
        }
    }

    private void DrawBoard()
    {
        this.Combo("##way", this.Settings.Way, x => x switch
        {
            CrucibleWay.Path => "Along the path, if there is one",
            CrucibleWay.Safe => "Few fights, many camps",
            _ => "Many fights, for points and loot",
        }, x => this.Settings.Way = x);
        this.Toggle("Pick the familiars for a fight", this.Settings.PickFighters, x => this.Settings.PickFighters = x, "Off: you pick them, and start the fight yourself.");
        this.Toggle("Take the loot", this.Settings.TakeLoot, x => this.Settings.TakeLoot = x);
        this.Toggle("Take something from chests", this.Settings.TakeTreasure, x => this.Settings.TakeTreasure = x);
        this.Toggle("Buy in shops", this.Settings.Shop, x => this.Settings.Shop = x);
        this.Toggle("Rest at camps", this.Settings.Rest, x => this.Settings.Rest = x);
        this.Toggle("Use items", this.Settings.UseItems, x => this.Settings.UseItems = x);
        this.Toggle("Leave out gear that needs another piece", this.Settings.RespectNeeds, x => this.Settings.RespectNeeds = x, "It is taken once you have the other piece.");
        this.Number("% health to heal in a fight", this.Settings.HealInFights, 0, 99, x => this.Settings.HealInFights = x);
        this.Number("% health to heal on the board", this.Settings.HealOnBoard, 0, 99, x => this.Settings.HealOnBoard = x, "Not when there is a camp before the next fight.");
        this.Number("% health below which a familiar sleeps at a camp", this.Settings.RestBelow, 0, 100, x => this.Settings.RestBelow = x,
            "The two with the least health. When all have more, you rest alone, which heals you more.");
    }

    private void DrawItems()
    {
        Search("##itemSearch", "Search items", ref this.itemSearch);
        using var table = ImRaii.Table("items", 3, ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg, new Vector2(0, ListHeight * app.Scale));
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Item"), ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn(Language.Of("Kind"), ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("##marks", ImGuiTableColumnFlags.WidthFixed, 100 * app.Scale);
        ImGui.TableHeadersRow();

        foreach (var item in CrucibleSheets.Items.Values
                     .Where(x => x.Name.Contains(this.itemSearch, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(x => CrucibleTeams.PlaceIn(this.Settings.FavoriteItems, x.Id)).ThenBy(x => x.Kind).ThenByDescending(x => x.Value).ThenBy(x => x.Id))
        {
            using var id = ImRaii.PushId((int)item.Id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text(item.Name);
            ImGui.TableNextColumn();
            Widgets.Text(item.Kind switch
            {
                CrucibleKind.Boost => "Lasting effect",
                CrucibleKind.Other => "Item",
                _ => item.Kind.ToString(),
            }, Theme.Muted);
            ImGui.TableNextColumn();
            this.Mark("favorite", FontAwesomeIcon.Star, "Take and buy first", this.Settings.FavoriteItems, item.Id, Theme.Accent);
            ImGui.SameLine();
            this.Mark("block", FontAwesomeIcon.Ban, "Never take, buy or use", this.Settings.BlockedItems, item.Id, Theme.Danger);
        }
    }

    private static void Search(string id, string hint, ref string text)
    {
        ImGui.SetNextItemWidth(ComboWidth * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint(id, Language.Of(hint), ref text, 64);
    }

    /// <summary>A mark that is on or off. In a list with an order a new one comes last, and the arrow moves it up.</summary>
    private void Mark(string id, FontAwesomeIcon icon, string tooltip, ICollection<uint> marked, uint number, Vector4 color)
    {
        var isOn = marked.Contains(number);
        if (ui.IconButton(id, icon, tooltip, isOn ? color : null))
        {
            if (!marked.Remove(number))
                marked.Add(number);
            app.ConfigChanged();
        }

        if (id != "favorite" || marked is not List<uint> list || list.IndexOf(number) is not (> 0 and var place))
            return;
        ImGui.SameLine();
        if (!ui.IconButton("up", FontAwesomeIcon.ArrowUp, "Move up"))
            return;
        (list[place - 1], list[place]) = (list[place], list[place - 1]);
        app.ConfigChanged();
    }
}
