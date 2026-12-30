using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace TirelessDuty.UI;

internal sealed class SettingsPage(App app, Widgets ui)
{
    private Configuration Config => app.Config;

    public void Draw()
    {
        using var tabs = ImRaii.TabBar("settings");
        if (!tabs)
            return;
        this.DrawTab("Queue", this.DrawQueue);
        this.DrawTab("In a duty", this.DrawDuty);
        this.DrawTab("Other plugins", this.DrawPlugins);
    }

    private void DrawTab(string name, Action draw)
    {
        using var tab = ImRaii.TabItem(name);
        if (!tab)
            return;
        using var content = ImRaii.Child(name, Vector2.Zero);
        if (content)
            draw();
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
    }, value == 0 && min == 0 ? "off" : "", help);

    private void DrawQueue()
    {
        ui.SectionTitle("With real players");
        this.Toggle("Accept the duty when it is ready", this.Config.AutoAccept, x => this.Config.AutoAccept = x,
            "What came up is checked first: a duty or party setting that you didn't ask for is never accepted.");
        this.Number("seconds before accepting", this.Config.AcceptDelay, 0, 30, x => this.Config.AcceptDelay = x);
        this.Number("minutes in the queue at most", this.Config.LongestWait, 0, 240, x => this.Config.LongestWait = x);
        this.Toggle("Lead as the tank when there is a path", this.Config.LeadAsTank, x => this.Config.LeadAsTank = x,
            "Off: you walk yourself as the tank, and Tireless Duty fights. With any other role it follows the tank.");
        this.Number("seconds before a tank pulls in a trial", this.Config.PullDelay, 5, 120, x => this.Config.PullDelay = x);
        this.Number("seconds before leaving a finished duty", this.Config.LeaveDelay, 5, 300, x => this.Config.LeaveDelay = x,
            "Leave time to roll on the loot. Rolling is up to you.");
    }

    private void DrawDuty()
    {
        ui.SectionTitle("In a duty");
        this.Toggle("Open coffers", this.Config.Loot, x => this.Config.Loot = x);
        this.Toggle("Leave when it is done", this.Config.Leave, x => this.Config.Leave = x, "Off: Tireless Duty stops after the first duty and leaves you inside.");
        this.Toggle("Pull wall to wall with NPCs", this.Config.WallToWall, x => this.Config.WallToWall = x, "Uses the steps of a path that are made for it. Never with real players.");
        this.Number("defeats before giving up without real players", this.Config.MostDeaths, 0, 50, x => this.Config.MostDeaths = x);

        ui.SectionTitle("Paths");
        this.Toggle("Learn paths", this.Config.LearnPaths, x => this.Config.LearnPaths = x, "Writes down the way through a dungeon without a path. It is only used once you switch it on.");
        this.Toggle("Use the paths of an installed AutoDuty", this.Config.UseAutoDutyPaths, x =>
        {
            this.Config.UseAutoDutyPaths = x;
            app.Paths.Reload();
        }, "They are only read, never changed.");

        ui.SectionTitle("Fighting");
        ui.EnumCombo("##rotation", this.Config.Rotation, x => x switch
        {
            RotationChoice.Automatic => "What is installed",
            RotationChoice.WrathCombo => "Wrath Combo",
            RotationChoice.RotationSolver => "Rotation Solver",
            _ => "I fight myself",
        }, x =>
        {
            this.Config.Rotation = x;
            app.ConfigChanged();
        }, 240 * app.Scale);
        Widgets.Wrapped("BossMod or BossModReborn dodges, when it is installed.", Theme.Muted);
    }

    private void DrawPlugins()
    {
        ui.SectionTitle("Tireless");
        this.Toggle("Run duties for Tireless", this.Config.AnswerForAutoDuty, x => this.Config.AnswerForAutoDuty = x,
            "Tireless asks AutoDuty to run its dungeons. Tireless Duty answers in its place, as long as AutoDuty isn't installed.");
        Widgets.Wrapped(app.AnswersForAutoDuty ? "Tireless Duty answers for AutoDuty now." : this.Config.AnswerForAutoDuty ? "AutoDuty is installed, so it answers itself." : "Off.",
            app.AnswersForAutoDuty ? Theme.Good : Theme.Muted);

        ui.SectionTitle("Real players");
        this.Toggle("Other plugins may queue with real players", this.Config.OthersMayMatch, x => this.Config.OthersMayMatch = x,
            "Off: only you can start a duty with other players.");
    }
}
