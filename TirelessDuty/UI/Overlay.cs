using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>A small window that shows what is going on.</summary>
internal sealed class Overlay : Window
{
    private const ImGuiWindowFlags Always = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoFocusOnAppearing;

    private static readonly (ChoreKind Kind, FontAwesomeIcon Icon)[] Buttons =
    [
        (ChoreKind.Repair, FontAwesomeIcon.Wrench), (ChoreKind.Gear, FontAwesomeIcon.Tshirt), (ChoreKind.Materia, FontAwesomeIcon.Gem),
        (ChoreKind.Desynth, FontAwesomeIcon.Recycle), (ChoreKind.Deliver, FontAwesomeIcon.Medal), (ChoreKind.Coffers, FontAwesomeIcon.BoxOpen),
        (ChoreKind.Retainers, FontAwesomeIcon.Bell), (ChoreKind.Home, FontAwesomeIcon.Home),
    ];

    private readonly App app;
    private readonly Widgets ui;
    private readonly Action openMain;
    private IDisposable? theme;
    private float height;

    public Overlay(App app, Action openMain)
        : base("Tireless Duty###TirelessDutyOverlay", Always)
    {
        this.app = app;
        this.ui = new Widgets(app);
        this.openMain = openMain;
        this.IsOpen = true;
        this.RespectCloseHotkey = false;
        this.DisableWindowSounds = true;
    }

    public override bool DrawConditions() =>
        this.app.Config.ShowOverlay && Svc.ClientState.IsLoggedIn && (this.app.Session.IsRunning || !this.app.Config.OverlayOnlyWhenRunning);

    public override void PreDraw()
    {
        this.theme = Theme.Push(this.app.Scale);
        this.Flags = Always | (this.app.Config.OverlayLocked ? ImGuiWindowFlags.NoMove : 0) | (this.app.Config.OverlayPlain ? ImGuiWindowFlags.NoBackground : 0);
    }

    public override void Draw()
    {
        var now = ImGui.GetWindowHeight();
        if (this.app.Config.OverlayGrowsUp && this.height > 0 && now != this.height)
            ImGui.SetWindowPos(ImGui.GetWindowPos() + new Vector2(0, this.height - now));
        this.height = now;

        var session = this.app.Session;
        if (session.IsRunning)
        {
            if (this.ui.IconButton("stop", FontAwesomeIcon.Stop, "Stop", Theme.Danger))
                session.Stop(Session.ByPlayer);
            ImGui.SameLine(0, 0);
            if (this.ui.IconButton("pause", session.IsPaused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause, session.IsPaused ? "Go on" : "Pause"))
                session.Pause(!session.IsPaused);
        }
        else if (Player.InDuty)
        {
            if (this.ui.IconButton("here", FontAwesomeIcon.Play, "Play this duty", Theme.Accent))
                this.app.StartHere();
        }
        else if (this.ui.IconButton("start", FontAwesomeIcon.Play, "Start the list", Theme.Accent, this.app.Config.Plan.Count > 0))
        {
            this.app.StartPlan();
        }

        ImGui.SameLine(0, 0);
        if (this.ui.IconButton("open", FontAwesomeIcon.WindowMaximize, "Open Tireless Duty"))
            this.openMain();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var name = session.Duty?.Name ?? (session.Entry is { } entry ? this.app.Catalog.Name(entry) : "Tireless Duty");
        Widgets.Text(session.Plan is { Completed: > 0 } plan && session.IsRunning ? $"{name} ({plan.Completed} done)" : name, Theme.Text);
        Widgets.Text(session.IsPaused ? "Paused" : session.Status, session.IsRunning ? Theme.Accent : Theme.Muted);

        if (!this.app.Config.OverlayChores || session.IsRunning || Player.InDuty)
            return;
        foreach (var (kind, icon) in Buttons)
        {
            if (this.ui.IconButton(kind.ToString(), icon, session.ChoreBook[kind].Title) && session.Do(kind) is { } problem)
                Svc.Chat.PrintError(problem, "Tireless Duty");
            ImGui.SameLine(0, 0);
        }

        ImGui.NewLine();
    }

    public override void PostDraw()
    {
        this.theme?.Dispose();
        this.theme = null;
    }
}
