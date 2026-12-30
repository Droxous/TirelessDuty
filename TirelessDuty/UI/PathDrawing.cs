using System.Numerics;
using Dalamud.Bindings.ImGui;
using TirelessDuty.Core;

namespace TirelessDuty.UI;

/// <summary>Draws the next places of a path into the world.</summary>
internal sealed class PathDrawing(App app)
{
    /// <summary>Of a path that is being changed, all places that aren't too far away.</summary>
    private const float Sight = 80;

    public void Draw()
    {
        if (!Svc.ClientState.IsLoggedIn || Svc.Objects.LocalPlayer is not { } own)
            return;

        if (app.Editing is { Edit: var edit } && edit.TerritoryId == Svc.ClientState.TerritoryType)
            Draw(edit.Steps.Index().Where(x => x.Item.At is { } at && Vector3.Distance(at, own.Position) < Sight).Select(x => (x.Index, x.Item)), null);
        else if (app.Config.DrawSteps > 0 && app.Session.PathDriver is { } driver)
            Draw(driver.Ahead(app.Config.DrawSteps), own.Position);
    }

    private static void Draw(IEnumerable<(int Index, PathStep Step)> steps, Vector3? from)
    {
        var draw = ImGui.GetBackgroundDrawList();
        var last = from;
        foreach (var (index, step) in steps)
        {
            var at = step.At!.Value;
            var isSeen = Svc.GameGui.WorldToScreen(at, out var point);
            if (last is { } before && Svc.GameGui.WorldToScreen(before, out var start) && isSeen)
                draw.AddLine(start, point, Theme.Accent.Fade(0.6f).U32(), 2);
            last = at;
            if (!isSeen)
                continue;
            var color = step.Kind == StepKind.Boss ? Theme.Danger : step.Kind == StepKind.Move ? Theme.Accent : Theme.Warning;
            draw.AddCircleFilled(point, 5, color.U32());
            draw.AddText(point + new Vector2(8, -8), Theme.Text.U32(), step.Kind == StepKind.Move ? $"{index}" : $"{index} {Language.Of(PathEditor.NameOf(step.Kind))}");
        }
    }
}
