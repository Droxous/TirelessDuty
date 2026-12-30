using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>What is going on, and the list of what comes next.</summary>
internal sealed class RunPage(App app, Widgets ui, Action openDuties)
{
    public static string ModeName(EntryMode mode) => mode switch
    {
        EntryMode.Support => "Duty Support",
        EntryMode.Matched => "Real party",
        _ => "Unrestricted",
    };

    public void Draw()
    {
        this.DrawState();
        this.DrawPlugins();
        ui.SectionTitle("List");
        this.DrawList();
        ui.SectionTitle("When to stop");
        this.DrawRules();
        this.DrawLog();
    }

    private void DrawState()
    {
        var session = app.Session;
        ui.Heading(session.IsRunning ? session.Duty?.Name ?? (session.Entry is { } entry ? app.Catalog.Name(entry) : "Tireless Duty") : "Ready when you are");
        Widgets.Wrapped(session.Status, session.IsRunning ? Theme.Accent : Theme.Muted);
        if (session.Drive is { } drive)
        {
            Widgets.Text(drive switch
            {
                DriveMode.Path => "Leads along a path",
                DriveMode.Follow => "Follows the party",
                DriveMode.Arena => "Fights in the arena",
                _ => "You walk, it fights",
            }, Theme.Muted);
        }

        ImGui.Dummy(ui.S(0, 2));
        if (session.IsRunning)
        {
            if (ui.Button("stop", FontAwesomeIcon.Stop, "Stop", Theme.Danger))
                session.Stop("Stopped.");
            if (session.Plan is { } plan)
            {
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                Widgets.Text($"{plan.Completed} done, {plan.Failed} failed", Theme.Muted);
            }

            return;
        }

        if (Player.InDuty)
        {
            if (ui.Button("here", FontAwesomeIcon.Play, "Play this duty", Theme.Accent, filled: true))
                app.StartHere();
            return;
        }

        var problem = session.FindProblem(app.Config.Plan);
        if (ui.Button("start", FontAwesomeIcon.Play, "Start", Theme.Accent, problem is null, filled: true))
            app.StartPlan();
        ImGui.SameLine();
        if (ui.Button("daily", FontAwesomeIcon.CalendarDay, "Add today's roulettes") && app.AddDailyRoulettes() == 0)
            Svc.Chat.Print("There is no roulette with a bonus left that you can queue for now.", "Tireless Duty");
        ui.Tooltip("Puts every roulette on the list that you can queue for and that still has its daily bonus. They are played with real players.");
        if (problem is not null && app.Config.Plan.Count > 0)
            Widgets.Wrapped(problem, Theme.Warning);
        if (app.Config.Plan.Any(x => x.Mode == EntryMode.Matched))
            Widgets.Wrapped("The list has duties with real players. Stay at the keyboard: they notice when nobody is there.", Theme.Warning);
    }

    private void DrawPlugins()
    {
        foreach (var problem in new[] { app.Navigation.FindProblem(), app.Rotation.FindProblem(), app.BossMod.IsAvailable ? null : "BossMod isn't installed, so nothing is dodged in fights." })
        {
            if (problem is not null)
                Widgets.Wrapped(problem, Theme.Warning);
        }
    }

    private void DrawList()
    {
        var plan = app.Config.Plan;
        if (plan.Count == 0)
        {
            Widgets.Text("Nothing yet.", Theme.Muted);
            if (ui.Button("add", FontAwesomeIcon.Plus, "Add duties"))
                openDuties();
            return;
        }

        using var disabled = ImRaii.Disabled(app.Session.IsRunning);
        using var table = ImRaii.Table("plan", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;
        ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthStretch);

        (int From, int To)? move = null;
        int? remove = null;
        for (var i = 0; i < plan.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var entry = plan[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            var isCurrent = app.Session.IsRunning && ReferenceEquals(app.Session.Entry, entry);
            Widgets.Text(app.Catalog.Name(entry), isCurrent ? Theme.Accent : Theme.Text);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(ModeName(entry.Mode), Theme.Muted);

            ImGui.TableNextColumn();
            if (entry.IsRoulette)
            {
                var bonus = entry.OnlyForBonus;
                if (ImGui.Checkbox("bonus only", ref bonus))
                {
                    plan[i] = entry with { OnlyForBonus = bonus };
                    app.ConfigChanged();
                }

                ui.Tooltip("Left out once today's bonus is earned");
            }

            ImGui.TableNextColumn();
            var runs = entry.Runs;
            ImGui.SetNextItemWidth(90 * app.Scale);
            if (ImGui.InputInt("##runs", ref runs, 1, 5))
            {
                plan[i] = entry with { Runs = Math.Clamp(runs, 1, 999) };
                app.ConfigChanged();
            }

            ui.Tooltip("How many times");

            ImGui.TableNextColumn();
            if (ui.IconButton("up", FontAwesomeIcon.ArrowUp, "Earlier", enabled: i > 0))
                move = (i, i - 1);
            ImGui.SameLine(0, 0);
            if (ui.IconButton("down", FontAwesomeIcon.ArrowDown, "Later", enabled: i < plan.Count - 1))
                move = (i, i + 1);
            ImGui.SameLine(0, 0);
            if (ui.IconButton("remove", FontAwesomeIcon.Times, "Take it off the list"))
                remove = i;
        }

        if (move is { } swap)
            (plan[swap.From], plan[swap.To]) = (plan[swap.To], plan[swap.From]);
        if (remove is { } index)
            plan.RemoveAt(index);
        if (move is not null || remove is not null)
            app.ConfigChanged();
    }

    private void DrawRules()
    {
        var rules = app.Config.Rules;
        void Number(string label, int value, int max, Action<int> set, string? help = null) => ui.Number(label, value, 0, max, x =>
        {
            set(x);
            app.ConfigChanged();
        }, value == 0 ? "off" : "", help);

        ui.Toggle("Start over after the last one", rules.Repeat, x =>
        {
            rules.Repeat = x;
            app.ConfigChanged();
        });
        if (rules.Repeat)
            Number("runs in total", rules.Runs, 9999, x => rules.Runs = x);
        Number("is the level to reach", rules.Level, 100, x => rules.Level = x);
        Number("minutes", rules.Minutes, 1440, x => rules.Minutes = x, "A run that has started is finished first");
        Number("failed runs in a row", rules.Failures, 20, x => rules.Failures = x);
        Number("free slots in your bags at least", rules.FreeSlots, 140, x => rules.FreeSlots = x);
    }

    private void DrawLog()
    {
        if (app.Session.Log.Count == 0)
            return;
        ui.SectionTitle("What happened");
        foreach (var (time, text) in app.Session.Log.AsEnumerable().Reverse().Take(50))
        {
            Widgets.Text($"{time:HH:mm}", Theme.Faint);
            ImGui.SameLine();
            Widgets.Wrapped(text, Theme.Muted);
        }
    }
}
