using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace TirelessDuty.UI;

internal enum Page
{
    Run,
    Duties,
    Goals,
    Week,
    Party,
    Chores,
    Paths,
    History,
    Check,
    Log,
    Settings,
}

/// <summary>Navigation on the left, the selected page on the right.</summary>
internal sealed class MainWindow : Window
{
    private readonly App app;
    private readonly Widgets ui;
    private readonly RunPage run;
    private readonly DutiesPage duties;
    private readonly PartyPage party;
    private readonly ChoresPage chores;
    private readonly GoalsPage goals;
    private readonly WeekPage week;
    private readonly PathsPage paths;
    private readonly HistoryPage history;
    private readonly CheckPage check;
    private readonly LogPage log;
    private readonly SettingsPage settings;
    private Page page;
    private IDisposable? theme;

    public MainWindow(App app)
        : base("Tireless Duty###TirelessDutyMain", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.app = app;
        this.ui = new Widgets(app);
        this.run = new RunPage(app, this.ui, () => this.page = Page.Duties, () => this.page = Page.Log);
        this.duties = new DutiesPage(app, this.ui);
        this.party = new PartyPage(app, this.ui);
        this.chores = new ChoresPage(app, this.ui);
        this.goals = new GoalsPage(app, this.ui);
        this.week = new WeekPage(app, this.ui);
        this.paths = new PathsPage(app, this.ui);
        this.history = new HistoryPage(app, this.ui);
        this.check = new CheckPage(app, this.ui);
        this.log = new LogPage(app, this.ui);
        this.settings = new SettingsPage(app, this.ui);
        this.Size = new Vector2(900, 620);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(760, 480), MaximumSize = new Vector2(float.MaxValue) };
    }

    public void Open(Page wanted)
    {
        this.page = wanted;
        this.IsOpen = true;
        this.BringToFront();
    }

    public override void PreDraw() => this.theme = Theme.Push(this.app.Scale);

    public override void Draw()
    {
        using (ImRaii.PushColor(ImGuiCol.ChildBg, Theme.Sidebar))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, this.ui.S(12, 14)))
        using (var sidebar = ImRaii.Child("sidebar", new Vector2(168 * this.app.Scale, 0), false, ImGuiWindowFlags.AlwaysUseWindowPadding))
        {
            if (sidebar)
                this.DrawSidebar();
        }

        ImGui.SameLine(0, 0);
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, this.ui.S(18, 14));
        using var content = ImRaii.Child("content", Vector2.Zero, false, ImGuiWindowFlags.AlwaysUseWindowPadding);
        if (!content)
            return;

        if (this.page is Page.Run or Page.Duties or Page.Goals or Page.Week or Page.Party or Page.Chores && !Svc.ClientState.IsLoggedIn)
        {
            this.ui.Empty(FontAwesomeIcon.Moon, "No character logged in", "This shows up once you are in the game.");
            return;
        }

        switch (this.page)
        {
            case Page.Run:
                this.run.Draw();
                break;
            case Page.Duties:
                this.duties.Draw();
                break;
            case Page.Goals:
                this.goals.Draw();
                break;
            case Page.Week:
                this.week.Draw();
                break;
            case Page.Party:
                this.party.Draw();
                break;
            case Page.Chores:
                this.chores.Draw();
                break;
            case Page.Paths:
                this.paths.Draw();
                break;
            case Page.History:
                this.history.Draw();
                break;
            case Page.Check:
                this.check.Draw();
                break;
            case Page.Log:
                this.log.Draw();
                break;
            case Page.Settings:
                this.settings.Draw();
                break;
        }
    }

    public override void PostDraw()
    {
        this.theme?.Dispose();
        this.theme = null;
    }

    private void DrawSidebar()
    {
        this.DrawNavigation(Page.Run, FontAwesomeIcon.Play, "Run");
        this.DrawNavigation(Page.Duties, FontAwesomeIcon.Dungeon, "Duties");
        this.DrawNavigation(Page.Goals, FontAwesomeIcon.Bullseye, "Goals");
        this.DrawNavigation(Page.Week, FontAwesomeIcon.CalendarAlt, "This week");
        this.DrawNavigation(Page.Party, FontAwesomeIcon.Users, "Party Finder");
        this.DrawNavigation(Page.Chores, FontAwesomeIcon.Broom, "Chores");
        this.DrawNavigation(Page.Paths, FontAwesomeIcon.Route, "Paths");
        this.DrawNavigation(Page.History, FontAwesomeIcon.History, "History");
        this.DrawNavigation(Page.Check, FontAwesomeIcon.Stethoscope, "Check");
        this.DrawNavigation(Page.Log, FontAwesomeIcon.List, "Log");
        this.DrawNavigation(Page.Settings, FontAwesomeIcon.Cog, "Settings");
    }

    private void DrawNavigation(Page target, FontAwesomeIcon icon, string label)
    {
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 34 * this.app.Scale);
        var origin = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton(label, size))
            this.page = target;

        var active = this.page == target;
        var draw = ImGui.GetWindowDrawList();
        if (active || ImGui.IsItemHovered())
            draw.AddRectFilled(origin, origin + size, (active ? Theme.PanelHover : Theme.Panel).U32(), 6 * this.app.Scale);

        using (this.app.PushIconFont())
        {
            var glyph = icon.ToIconString();
            var center = origin + new Vector2(20 * this.app.Scale, size.Y / 2);
            draw.AddText(center - (ImGui.CalcTextSize(glyph) / 2), (active ? Theme.Accent : Theme.Faint).U32(), glyph);
        }

        draw.AddText(origin + new Vector2(38 * this.app.Scale, (size.Y - ImGui.GetTextLineHeight()) / 2), (active ? Theme.Text : Theme.Muted).U32(), Language.Of(label));
    }
}
