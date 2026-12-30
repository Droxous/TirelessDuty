using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.UI;

namespace TirelessDuty.Crucible;

/// <summary>A map of the board, with the squares, the ways between them and where the player is.</summary>
internal sealed class BoardWindow : Window
{
    private const float Dot = 9;

    private readonly App app;
    private uint shown;
    private CrucibleBoard? board;
    private IDisposable? theme;

    public BoardWindow(App app)
        : base("Crucible board###TirelessDutyBoard")
    {
        this.app = app;
        this.IsOpen = true;
        this.Size = new Vector2(420, 420);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.RespectCloseHotkey = false;
    }

    public override bool DrawConditions()
    {
        if (!this.app.Config.Crucible.ShowBoard || !Player.InDuty || Player.IsLoading)
            return false;
        if (this.shown != Player.CurrentDuty)
        {
            this.shown = Player.CurrentDuty;
            this.board = this.app.Catalog.Duty(this.shown) is { Kind: DutyKind.Crucible } duty ? CrucibleDriver.ReadBoard(duty) : null;
        }

        return this.board is { Stops.Count: > 0 };
    }

    public override void OnClose()
    {
        // The cross means the same as the setting.
        this.app.Config.Crucible.ShowBoard = false;
        this.app.ConfigChanged();
        this.IsOpen = true;
    }

    public override void PreDraw() => this.theme = Theme.Push(this.app.Scale);

    public override void Draw()
    {
        var stops = this.board!.Stops;
        var low = stops.Select(x => x.At).Aggregate(Vector2.Min);
        var size = Vector2.Max(stops.Select(x => x.At).Aggregate(Vector2.Max) - low, Vector2.One);
        var border = new Vector2(Dot * 2 * this.app.Scale);
        var space = ImGui.GetContentRegionAvail() - (border * 2) - new Vector2(0, ImGui.GetTextLineHeightWithSpacing());
        var scale = Math.Max(Math.Min(space.X / size.X, space.Y / size.Y), 0.1f);
        var origin = ImGui.GetCursorScreenPos() + border;
        var draw = ImGui.GetWindowDrawList();

        foreach (var stop in stops)
        {
            foreach (var next in this.board.Next(stop))
                draw.AddLine(Place(stop.At), Place(next.At), Theme.Faint.U32(), 1.5f * this.app.Scale);
        }

        var goal = this.app.Session.BoardGoal;
        CrucibleStop? pointed = null;
        foreach (var stop in stops)
        {
            var at = Place(stop.At);
            draw.AddCircleFilled(at, Dot * this.app.Scale, ColorOf(stop.Kind).U32());
            if (stop.Id == goal?.Id)
                draw.AddCircle(at, (Dot + 4) * this.app.Scale, Theme.Accent.U32(), 0, 2 * this.app.Scale);
            if (Vector2.Distance(ImGui.GetMousePos(), at) < Dot * this.app.Scale)
                pointed = stop;
        }

        var own = new Vector2(Player.Position.X, Player.Position.Z);
        if (this.board.StopAt(own) is not null)
            draw.AddCircleFilled(Place(own), 4 * this.app.Scale, Theme.Text.U32());

        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, Math.Max((size.Y * scale) + (border.Y * 2), 1)));
        Widgets.Text(pointed is not null ? pointed.Kind.ToString() : goal is not null ? $"Next: {goal.Kind}" : "Point at a square to see what it is.", Theme.Muted);

        Vector2 Place(Vector2 at) => origin + ((at - low) * scale);
    }

    public override void PostDraw()
    {
        this.theme?.Dispose();
        this.theme = null;
    }

    private static Vector4 ColorOf(CrucibleStopKind kind) => kind switch
    {
        CrucibleStopKind.Boss or CrucibleStopKind.Elite => Theme.Danger,
        CrucibleStopKind.Enemy => Theme.Warning,
        CrucibleStopKind.Camp => Theme.Good,
        CrucibleStopKind.Shop or CrucibleStopKind.Treasure => Theme.Accent,
        _ => Theme.Muted,
    };
}
