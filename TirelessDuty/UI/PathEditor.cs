using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>Changes one path. Its places are drawn into the world meanwhile.</summary>
internal sealed class PathEditor(App app, Widgets ui)
{
    private const int LongestText = 4000;

    /// <summary>What someone would add by hand. Unsupported steps only come from other plugins.</summary>
    private static readonly StepKind[] Kinds = [.. Enum.GetValues<StepKind>().Where(x => x != StepKind.Unsupported)];

    private static readonly StepScope[] Scopes = [StepScope.Synced, StepScope.Unsynced, StepScope.WallToWall, StepScope.Loot];

    private int selected = -1;
    private string text = "";
    private string? textProblem;
    private bool sureToLeave;

    public void Draw()
    {
        var (stored, edit) = app.Editing!.Value;
        var name = edit.Name;
        ImGui.SetNextItemWidth(Math.Min(420 * app.Scale, ImGui.GetContentRegionAvail().X));
        if (ImGui.InputText("##name", ref name, 120))
            edit.Rename(name);

        if (ui.Button("save", FontAwesomeIcon.Save, "Save", Theme.Accent, edit.IsChanged && edit.Name.Trim().Length > 0, filled: true))
            this.Save(stored, edit);
        ImGui.SameLine();
        if (ui.Button("back", FontAwesomeIcon.ArrowLeft, edit.IsChanged && this.sureToLeave ? "Click again to drop the changes" : "Back"))
        {
            if (!edit.IsChanged || this.sureToLeave)
            {
                this.Close();
                return;
            }

            this.sureToLeave = true;
        }

        var isHere = Svc.ClientState.TerritoryType == edit.TerritoryId;
        ImGui.SameLine();
        if (ui.Button("add", FontAwesomeIcon.MapMarkerAlt, "Add a step here", enabled: isHere))
            this.Add(edit, new PathStep(StepKind.Move) { At = Player.Position });
        ImGui.SameLine();
        if (ui.Button("empty", FontAwesomeIcon.Plus, "Add a step without a place"))
            this.Add(edit, new PathStep(StepKind.Wait) { Args = ["1000"] });
        if (!isHere)
            Widgets.Text("Go into this duty to add places, for example with an unrestricted party.", Theme.Muted);

        var half = (ImGui.GetContentRegionAvail().X - (10 * app.Scale)) / 2;
        using (var list = ImRaii.Child("steps", new Vector2(half, 0)))
        {
            if (list)
                this.DrawSteps(edit);
        }

        ImGui.SameLine(0, 10 * app.Scale);
        using var details = ImRaii.Child("details", Vector2.Zero);
        if (!details)
            return;
        if (this.selected >= 0 && this.selected < edit.Steps.Count)
            this.DrawDetails(stored, edit, this.selected, isHere);
        else
            Widgets.Text("Pick a step to change it.", Theme.Muted);
    }

    private void DrawSteps(PathEdit edit)
    {
        for (var i = 0; i < edit.Steps.Count; i++)
        {
            var step = edit.Steps[i];
            using var id = ImRaii.PushId(i);
            using var color = ImRaii.PushColor(ImGuiCol.Text, step.Kind switch
            {
                StepKind.Unsupported => Theme.Danger,
                StepKind.Note => Theme.Faint,
                StepKind.Boss => Theme.Warning,
                _ => Theme.Text,
            });
            var line = $"{i}  {NameOf(step.Kind)}  {string.Join(", ", step.Args)}";
            if (step.Note.Length > 0)
                line += $"  ({step.Note})";
            if (ImGui.Selectable(line, this.selected == i))
                this.Select(edit, i);
        }
    }

    private void DrawDetails(Driving.StoredPath stored, PathEdit edit, int at, bool isHere)
    {
        var step = edit.Steps[at];
        if (ui.IconButton("up", FontAwesomeIcon.ArrowUp, "Earlier", enabled: at > 0))
        {
            edit.Move(at, at - 1);
            this.Select(edit, at - 1);
            return;
        }

        ImGui.SameLine(0, 0);
        if (ui.IconButton("down", FontAwesomeIcon.ArrowDown, "Later", enabled: at < edit.Steps.Count - 1))
        {
            edit.Move(at, at + 1);
            this.Select(edit, at + 1);
            return;
        }

        ImGui.SameLine(0, 0);
        if (ui.IconButton("copy", FontAwesomeIcon.Copy, "Copy it"))
        {
            this.Add(edit, step);
            return;
        }

        ImGui.SameLine(0, 0);
        if (ui.IconButton("remove", FontAwesomeIcon.Trash, "Remove it"))
        {
            edit.Remove(at);
            this.Select(edit, Math.Min(at, edit.Steps.Count - 1));
            return;
        }

        ImGui.SameLine(0, 0);
        if (ui.IconButton("play", FontAwesomeIcon.Play, "Save, and play the duty from this step", Theme.Accent, isHere && Player.InDuty && !app.Session.IsRunning) && this.Save(stored, edit))
        {
            app.Paths.Choose(edit.TerritoryId, Player.JobId, stored.Id);
            app.ConfigChanged();
            app.StartHere(at);
        }

        ImGui.SetNextItemWidth(220 * app.Scale);
        using (var combo = ImRaii.Combo("What", NameOf(step.Kind), ImGuiComboFlags.HeightLarge))
        {
            if (combo)
            {
                foreach (var kind in Kinds)
                {
                    if (ImGui.Selectable(NameOf(kind), kind == step.Kind))
                        this.Change(edit, at, step with { Kind = kind });
                }
            }
        }

        this.DrawPlace(edit, at, step, isHere);

        var arguments = string.Join("; ", step.Args);
        ImGui.SetNextItemWidth(220 * app.Scale);
        if (ImGui.InputText("With", ref arguments, 400))
            this.Change(edit, at, step with { Args = [.. arguments.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)] });
        ui.Tooltip(HelpOf(step.Kind) + "\nSeveral values are separated with a semicolon.");
        Widgets.Wrapped(HelpOf(step.Kind), Theme.Muted);

        var note = step.Note;
        ImGui.SetNextItemWidth(220 * app.Scale);
        if (ImGui.InputText("Note", ref note, 200))
            this.Change(edit, at, step with { Note = note });

        Widgets.Text("Only for runs that are", Theme.Muted);
        foreach (var scope in Scopes)
        {
            if (scope != Scopes[0])
                ImGui.SameLine();
            var on = step.Scope.HasFlag(scope);
            if (ImGui.Checkbox(scope switch
                {
                    StepScope.Synced => "synced",
                    StepScope.Unsynced => "unrestricted",
                    StepScope.WallToWall => "wall to wall",
                    _ => "for loot",
                }, ref on))
                this.Change(edit, at, step with { Scope = on ? step.Scope | scope : step.Scope & ~scope });
        }

        ui.SectionTitle("Everything about it", "Conditions can only be changed here: \"when\" decides on arrival, \"while\" ends the step early, and \"until\" repeats it.");
        ImGui.InputTextMultiline("##text", ref this.text, LongestText, new Vector2(-1, 170 * app.Scale));
        if (ui.Button("apply", FontAwesomeIcon.Check, "Use this text", enabled: this.text != PathFile.WriteStep(step)))
        {
            try
            {
                this.Change(edit, at, PathFile.ReadStep(this.text));
                this.textProblem = null;
            }
            catch (FormatException e)
            {
                this.textProblem = e.Message;
            }
        }

        if (this.textProblem is not null)
            Widgets.Wrapped(this.textProblem, Theme.Warning);
    }

    private void DrawPlace(PathEdit edit, int at, PathStep step, bool isHere)
    {
        if (step.At is { } place)
        {
            ImGui.SetNextItemWidth(220 * app.Scale);
            if (ImGui.InputFloat3("Where", ref place))
                this.Change(edit, at, step with { At = place });
            if (isHere)
                Widgets.Text(string.Create(CultureInfo.CurrentCulture, $"{Vector3.Distance(place, Player.Position):0.0} yalms from you"), Theme.Muted);
        }

        if (ui.Button("here", FontAwesomeIcon.MapMarkerAlt, "Where I stand", enabled: isHere))
            this.Change(edit, at, step with { At = Player.Position });
        ImGui.SameLine();
        if (ui.Button("nowhere", FontAwesomeIcon.Times, "Without a place", enabled: step.At is not null))
            this.Change(edit, at, step with { At = null });
        if (Svc.Targets.Target is not { } target)
            return;
        ImGui.SameLine();
        if (ui.Button("target", FontAwesomeIcon.Crosshairs, "With my target"))
            this.Change(edit, at, step with { Args = [target.BaseId.ToString(CultureInfo.InvariantCulture)] });
        ui.Tooltip($"{target.Name}: {target.BaseId}");
    }

    /// <summary>After the one that is picked, or at the end.</summary>
    private void Add(PathEdit edit, PathStep step)
    {
        var at = this.selected >= 0 && this.selected < edit.Steps.Count ? this.selected + 1 : edit.Steps.Count;
        edit.Insert(at, step);
        this.Select(edit, at);
    }

    private void Change(PathEdit edit, int at, PathStep step)
    {
        edit.Replace(at, step);
        this.Select(edit, at);
    }

    private void Select(PathEdit edit, int at)
    {
        this.selected = at;
        this.textProblem = null;
        this.sureToLeave = false;
        this.text = at >= 0 && at < edit.Steps.Count ? PathFile.WriteStep(edit.Steps[at]) : "";
    }

    private bool Save(Driving.StoredPath stored, PathEdit edit)
    {
        if (!edit.IsChanged)
            return true;
        try
        {
            var path = edit.Finish();
            app.Paths.Update(stored, path);
            edit.Saved();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "The path can't be saved");
            Svc.Chat.PrintError($"The path can't be saved: {e.Message}", "Tireless Duty");
            return false;
        }
    }

    private void Close()
    {
        app.Editing = null;
        this.selected = -1;
        this.sureToLeave = false;
    }

    private static string NameOf(StepKind kind) => kind switch
    {
        StepKind.WaitFor => "Wait for something",
        StepKind.StopForCombat => "Stop for fights",
        StepKind.Interact => "Use an object",
        StepKind.Treasure => "Open a coffer",
        StepKind.KillInRange => "Clear the way",
        StepKind.GoToStep => "Go to a step",
        StepKind.AnswerYesNo => "Answer yes or no",
        StepKind.PickOption => "Pick an answer",
        StepKind.WalkForward => "Walk forward",
        StepKind.AnswerReward => "Take a reward",
        StepKind.JumpTo => "Jump to a place",
        StepKind.UseAction => "Use an action",
        StepKind.Face => "Look at a place",
        StepKind.BlueSpell => "Set a blue mage's spell",
        StepKind.BossModule => "Switch a boss module",
        StepKind.Mark => "Mark enemies",
        StepKind.Remember => "Remember an object",
        StepKind.Tend => "Heal friends",
        StepKind.Outlast => "Stay until someone is gone",
        _ => kind.ToString(),
    };

    private static string HelpOf(StepKind kind) => kind switch
    {
        StepKind.Wait or StepKind.WalkForward or StepKind.Attack => "Milliseconds, for example 1500.",
        StepKind.WaitFor => "Goes on once \"until\" holds, which is set below.",
        StepKind.StopForCombat or StepKind.Rotation or StepKind.Dodging => "on or off. It stays that way for the steps after it.",
        StepKind.Interact => "The number of the object. With several numbers the closest is used.",
        StepKind.KillInRange => "Yalms around the place, for example 20.",
        StepKind.GoToStep => "The number of a step, or -2 and +3 to count from this one.",
        StepKind.Command => "A command. Only a few harmless ones are allowed in paths.",
        StepKind.AnswerYesNo or StepKind.AnswerReward => "on for yes, off for no.",
        StepKind.PickOption or StepKind.Vote => "The place in the list, and the first one is 0.",
        StepKind.Target => "The number of the one to target.",
        StepKind.JumpTo => "The place to walk to as x, y, z, and milliseconds until the jump.",
        StepKind.UseAction => "The kind and the number of the action, for example Action; 7559.",
        StepKind.Face => "The place as x, y, z.",
        StepKind.BlueSpell => "on or off, and the number in the spellbook.",
        StepKind.BossModule => "on or off, and the name of the module.",
        StepKind.Mark => "Signs such as ignore1; attack1.",
        StepKind.Remember => "Pairs of a visible object and the one to use later, such as 5:7.",
        StepKind.Shoot => "on and the number of the machine, or off.",
        StepKind.Tend => "The number of the friends, and how many of them.",
        StepKind.Outlast => "The number of the one to stay with.",
        StepKind.Checkpoint => "Goes on from here after a defeat.",
        _ => "Nothing else is needed.",
    };
}
