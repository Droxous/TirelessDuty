using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Chores;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;
using Item = Lumina.Excel.Sheets.Item;

namespace TirelessDuty.UI;

/// <summary>What the character does outside of duties, when, and in which order.</summary>
internal sealed class ChoresPage(App app, Widgets ui)
{
    private const float ComboWidth = 240;

    private readonly Picker coffers = new(ui, () => Items(CofferChore.IsCoffer));
    private readonly Picker consumables = new(ui, () => EatChore.All.Select(x => (x.RowId, x.Name.ExtractText())));
    private ChoreKind? opened;
    private string? refused;

    private Configuration Config => app.Config;

    public void Draw()
    {
        ui.Heading("Chores", "What to do before the first duty, between two duties, and when everything is done. They are done from top to bottom.");
        if (this.refused is not null)
            Widgets.Wrapped(this.refused, Theme.Warning);

        using var table = ImRaii.Table("chores", 8, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail());
        if (!table)
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(Language.Of("Chore"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Language.Of("Before"));
        ImGui.TableSetupColumn(Language.Of("Between"));
        ImGui.TableSetupColumn(Language.Of("After"));
        ImGui.TableSetupColumn(Language.Of("In the queue"));
        ImGui.TableSetupColumn(Language.Of("Every"));
        ImGui.TableSetupColumn("##move");
        ImGui.TableSetupColumn("##now");
        ImGui.TableHeadersRow();

        (int From, int To)? move = null;
        for (var i = 0; i < this.Config.Chores.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            this.DrawChore(this.Config.Chores[i], i, ref move);
        }

        if (move is not { } swap)
            return;
        (this.Config.Chores[swap.From], this.Config.Chores[swap.To]) = (this.Config.Chores[swap.To], this.Config.Chores[swap.From]);
        app.ConfigChanged();
    }

    private void DrawChore(ChoreSetting setting, int index, ref (int From, int To)? move)
    {
        var chore = app.Session.ChoreBook[setting.Kind];
        var isOn = setting.Times != ChoreTime.Never;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var isOpen = this.opened == setting.Kind;
        if (ui.IconButton("options", isOpen ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, isOpen ? "Close" : "Options"))
            this.opened = isOpen ? null : setting.Kind;
        ImGui.SameLine(0, 4 * app.Scale);
        ImGui.AlignTextToFramePadding();
        Widgets.Text(chore.Title, isOn ? Theme.Text : Theme.Muted);
        ui.Tooltip(chore.Description);

        foreach (var time in (ChoreTime[])[ChoreTime.Before, ChoreTime.Between, ChoreTime.After, ChoreTime.Waiting])
        {
            ImGui.TableNextColumn();
            if (time == ChoreTime.Waiting && !chore.WorksInQueue)
                continue;
            var on = setting.Times.HasFlag(time);
            if (ImGui.Checkbox($"##{time}", ref on))
            {
                setting.Times = on ? setting.Times | time : setting.Times & ~time;
                app.ConfigChanged();
            }
        }

        ImGui.TableNextColumn();
        if (setting.Times.HasFlag(ChoreTime.Between))
        {
            var every = setting.Every;
            ImGui.SetNextItemWidth(44 * app.Scale);
            if (ImGui.InputInt("##every", ref every))
            {
                setting.Every = Math.Clamp(every, 1, 999);
                app.ConfigChanged();
            }

            ui.Tooltip("Between duties only once every this many of them");
        }

        ImGui.TableNextColumn();
        if (ui.IconButton("up", FontAwesomeIcon.ArrowUp, "Earlier", enabled: index > 0))
            move = (index, index - 1);
        ImGui.SameLine(0, 0);
        if (ui.IconButton("down", FontAwesomeIcon.ArrowDown, "Later", enabled: index < this.Config.Chores.Count - 1))
            move = (index, index + 1);

        ImGui.TableNextColumn();
        if (ui.IconButton("now", FontAwesomeIcon.Play, "Do it now", Theme.Accent, !app.Session.IsRunning))
            this.refused = app.Session.Do(setting.Kind);

        if (!isOpen)
            return;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        using var indent = ImRaii.PushIndent(28 * app.Scale, false);
        Widgets.Wrapped(chore.Description, Theme.Muted);
        if (chore.FindProblem() is { } problem)
            Widgets.Wrapped(problem, Theme.Warning);
        ui.Number("free slots, and with fewer it is done", setting.SlotsBelow, 0, 140, x => this.Change(() => setting.SlotsBelow = x), setting.SlotsBelow == 0 ? "always" : "",
            "Before, between and after duties it is left out while your bags have more room. Zero does it always.");
        this.DrawOptions(setting.Kind);
        ImGui.Dummy(ui.S(0, 4));
    }

    private void DrawCraft()
    {
        var craft = app.Session.ChoreBook.Crafts;
        if (craft.FindProblem() is not null && this.Config.CraftList == 0 && craft.Lists.Count == 0)
            return;
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using (var combo = ImRaii.Combo("##list", craft.Lists.GetValueOrDefault(this.Config.CraftList) ?? Language.Of("Pick a list")))
        {
            foreach (var (id, name) in combo ? craft.Lists : [])
            {
                if (ImGui.Selectable($"{name}##{id}", id == this.Config.CraftList))
                    this.Change(() => this.Config.CraftList = id);
            }
        }

        if (!craft.IsDone)
            return;
        ImGui.SameLine();
        if (ui.Button("again", FontAwesomeIcon.Redo, "Craft it once more"))
            craft.Again();
    }

    private void DrawOptions(ChoreKind kind)
    {
        switch (kind)
        {
            case ChoreKind.Coffers:
                this.Gearset("Gearset to open them with", this.Config.CofferGearset, x => this.Config.CofferGearset = x);
                Widgets.Text("These stay closed:", Theme.Muted);
                foreach (var item in this.Config.KeptCoffers.ToList())
                {
                    if (this.Removable(item, this.coffers.Name(item)))
                        this.Change(() => this.Config.KeptCoffers.Remove(item));
                }

                if (this.coffers.Draw("coffers", "Keep a coffer closed") is { } coffer)
                    this.Change(() => this.Config.KeptCoffers.Add(coffer));
                break;

            case ChoreKind.Gear:
                this.Choose("##gear", this.Config.GearFrom, x => x switch
                {
                    GearSource.Gearsetter => "As Gearsetter says",
                    GearSource.Stylist => "As Stylist says",
                    _ => "As the game recommends",
                }, x => this.Config.GearFrom = x);
                break;

            case ChoreKind.Repair:
                this.Number("% condition, and below it is repaired", this.Config.RepairBelow, 1, 99, x => this.Config.RepairBelow = x);
                this.Choose("##repair", this.Config.RepairWith, x => x switch
                {
                    RepairChoice.DarkMatter => "Only with Dark Matter",
                    RepairChoice.Mender => "Only at a mender",
                    _ => "Dark Matter, or else a mender",
                }, x => this.Config.RepairWith = x);
                break;

            case ChoreKind.Desynth:
                this.Toggle("Leave high quality alone", this.Config.Desynth.NormalOnly, x => this.Config.Desynth.NormalOnly = x);
                this.Toggle("Only while it raises the skill", this.Config.Desynth.OnlyForSkill, x => this.Config.Desynth.OnlyForSkill = x);
                if (this.Config.Desynth.OnlyForSkill)
                    this.Number("levels that the skill may be above the item", this.Config.Desynth.SkillAbove, 0, 200, x => this.Config.Desynth.SkillAbove = x);
                this.Toggle("From the armoury chest, too", this.Config.DesynthArmoury, x => this.Config.DesynthArmoury = x);
                break;

            case ChoreKind.SellCards:
                this.Number("cards at least, so that the way is worth it", this.Config.SellCardsFrom, 1, 999, x => this.Config.SellCardsFrom = x);
                this.Number("slots that they take at least", this.Config.SellCardStacksFrom, 1, 140, x => this.Config.SellCardStacksFrom = x);
                break;

            case ChoreKind.Deliver:
                this.Choose("##deliver", this.Config.DeliverWith, x => x == DeliverWith.AutoRetainer ? "With AutoRetainer and its settings" : "With Tireless Duty", x => this.Config.DeliverWith = x);
                if (this.Config.DeliverWith == DeliverWith.TirelessDuty)
                    this.Toggle("Travel with the company's tickets", this.Config.UseTickets, x => this.Config.UseTickets = x);
                break;

            case ChoreKind.Shop when TirelessShopper.IsUsed:
                this.DrawShoppingLists();
                break;

            case ChoreKind.Shop:
                this.Choose("##shop", this.Config.ShopWith, x => x switch
                {
                    ShopCurrency.BicolorGemstones => "Bicolor gemstones",
                    ShopCurrency.Hunt => "Hunt currencies",
                    ShopCurrency.Mgp => "MGP",
                    ShopCurrency.Pvp => "PvP currencies",
                    ShopCurrency.Firmament => "Skybuilders' scrips",
                    ShopCurrency.OccultCrescent => "Occult Crescent",
                    _ => x.ToString(),
                }, x => this.Config.ShopWith = x);
                break;

            case ChoreKind.Retainers:
                this.DrawBell();
                this.Number("minutes that a retainer is waited for", this.Config.RetainerWait, 0, 60, x => this.Config.RetainerWait = x);
                break;

            case ChoreKind.OtherCharacters:
                this.Choose("##others", this.Config.OthersDo, x => x switch
                {
                    MultiMode.Retainers => "Only retainers",
                    MultiMode.Submersibles => "Only submersibles and airships",
                    _ => "Retainers and submersibles",
                }, x => this.Config.OthersDo = x);
                break;

            case ChoreKind.Commands:
                this.DrawCommands();
                break;

            case ChoreKind.Craft:
                this.DrawCraft();
                break;

            case ChoreKind.Wait:
                this.Number("seconds at least", this.Config.BreakSeconds, 0, 7200, x => this.Config.BreakSeconds = x);
                this.Number("seconds more at most", this.Config.BreakExtraSeconds, 0, 7200, x => this.Config.BreakExtraSeconds = x);
                break;

            case ChoreKind.Home:
                this.Choose("##home", this.Config.Home, NameOf, x => this.Config.Home = x);
                break;

            case ChoreKind.Eat:
                this.DrawConsumables();
                break;
        }
    }

    private void DrawBell()
    {
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using (var combo = ImRaii.Combo(Language.Of("Summoning bell"), Language.Of(Places.Bells.TryGetValue(this.Config.BellTerritory, out var bell) ? bell.Name : "At home")))
        {
            if (combo)
            {
                if (ImGui.Selectable(Language.Of("At home"), this.Config.BellTerritory == 0))
                    this.Change(() => this.Config.BellTerritory = 0);
                foreach (var (territory, place) in Places.Bells)
                {
                    if (ImGui.Selectable(Language.Of(place.Name), this.Config.BellTerritory == territory))
                        this.Change(() => this.Config.BellTerritory = territory);
                }
            }
        }

        if (this.Config.BellTerritory == 0)
            this.Choose("##bellhome", this.Config.BellHome, NameOf, x => this.Config.BellHome = x);
    }

    private void DrawShoppingLists()
    {
        var lists = app.Session.ChoreBook.Shopper.Lists;
        if (lists.Length == 0)
        {
            Widgets.Wrapped("Make a list in Tireless Shopper first.", Theme.Muted);
            return;
        }

        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using var combo = ImRaii.Combo(Language.Of("Shopping list"), lists.FirstOrDefault(x => x.Id == this.Config.ShopList).Name ?? Language.Of("Choose one"));
        if (!combo)
            return;
        foreach (var (id, name) in lists)
        {
            if (ImGui.Selectable($"{name}##{id}", id == this.Config.ShopList))
                this.Change(() => this.Config.ShopList = id);
        }
    }

    private void DrawCommands()
    {
        var commands = this.Config.Commands;
        for (var i = 0; i < commands.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var text = commands[i];
            ImGui.SetNextItemWidth(ComboWidth * app.Scale);
            if (ImGui.InputTextWithHint("##command", "/junkaway organize", ref text, 200))
                commands[i] = text;
            if (ImGui.IsItemDeactivatedAfterEdit())
                app.ConfigChanged();
            ImGui.SameLine(0, 2 * app.Scale);
            if (!ui.IconButton("remove", FontAwesomeIcon.Times, "Remove"))
                continue;
            commands.RemoveAt(i);
            app.ConfigChanged();
            break;
        }

        if (ui.Button("add", FontAwesomeIcon.Plus, "Add a command"))
            commands.Add("");
        foreach (var (name, command) in (ReadOnlySpan<(string, string)>)[("JunkAway", "/junkaway organize")])
        {
            if (commands.Contains(command) || !Ipc.IsLoaded(name))
                continue;
            ImGui.SameLine();
            if (ui.Button(name, FontAwesomeIcon.Magic, $"Tidy up with {name}"))
                this.Change(() => commands.Add(command));
        }
    }

    private void DrawConsumables()
    {
        this.Number("minutes left, and below it is used again", this.Config.ConsumeBelow, 1, 60, x => this.Config.ConsumeBelow = x);
        foreach (var chosen in this.Config.Consumables.ToList())
        {
            using var id = ImRaii.PushId($"{chosen.Id}{chosen.IsHq}");
            if (this.Removable(chosen.Id, this.consumables.Name(chosen.Id)))
                this.Change(() => this.Config.Consumables.Remove(chosen));
            ImGui.SameLine();
            var hq = chosen.IsHq;
            if (ImGui.Checkbox(Language.Of("high quality"), ref hq))
                this.Change(() => this.Config.Consumables[this.Config.Consumables.IndexOf(chosen)] = chosen with { IsHq = hq });
        }

        if (this.consumables.Draw("consumables", "Add food or a potion") is { } food && this.Config.Consumables.All(x => x.Id != food))
            this.Change(() => this.Config.Consumables.Add(new Consumable(food, Svc.Data.GetExcelSheet<Item>().GetRow(food).CanBeHq)));
    }

    /// <summary>A line with something from a list. Returns true when it has to go.</summary>
    private bool Removable(uint id, string name)
    {
        using var scope = ImRaii.PushId((int)id);
        var remove = ui.IconButton("remove", FontAwesomeIcon.Times, "Remove");
        ImGui.SameLine(0, 2 * app.Scale);
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Language.Of(name));
        return remove;
    }

    private void Gearset(string label, int value, Action<int> set)
    {
        if (GearsetCombo.Draw(app, label, value) is { } number)
            this.Change(() => set(number));
    }

    private void Choose<T>(string id, T value, Func<T, string> name, Action<T> set)
        where T : struct, Enum => ui.EnumCombo(id, value, name, x => this.Change(() => set(x)), ComboWidth * app.Scale);

    private void Toggle(string label, bool value, Action<bool> set) => ui.Toggle(label, value, x => this.Change(() => set(x)));

    private void Number(string label, int value, int min, int max, Action<int> set) => ui.Number(label, value, min, max, x => this.Change(() => set(x)));

    private void Change(Action change)
    {
        change();
        app.ConfigChanged();
    }

    private static string NameOf(Home home) => home switch
    {
        Home.Inn => "An inn",
        Home.Apartment => "My apartment",
        Home.House => "My house",
        Home.FreeCompany => "The Free Company's house",
        Home.Barracks => "The barracks",
        _ => "Nowhere",
    };

    private static IEnumerable<(uint Id, string Name)> Items(Func<Item, bool> which) =>
        Svc.Data.GetExcelSheet<Item>().Where(which).Select(x => (x.RowId, x.Name.ExtractText()));
}

/// <summary>The choice of a gearset.</summary>
internal static class GearsetCombo
{
    /// <summary>Returns the number that was picked in this moment, or null. Zero stands for no change.</summary>
    public static int? Draw(App app, string label, int value)
    {
        int? picked = null;
        ImGui.SetNextItemWidth(220 * app.Scale);
        var sets = Gearsets.All();
        var current = sets.FirstOrDefault(x => x.Number == value);
        using var combo = ImRaii.Combo(Language.Of(label), Language.Of(value == 0 ? "Stay as you are" : current.Number == 0 ? $"Gearset {value} (missing)" : $"{current.Number}. {current.Name}"));
        if (!combo)
            return null;
        if (ImGui.Selectable(Language.Of("Stay as you are"), value == 0))
            picked = 0;
        foreach (var (number, _, name) in sets)
        {
            if (ImGui.Selectable($"{number}. {name}", number == value))
                picked = number;
        }

        return picked;
    }
}
