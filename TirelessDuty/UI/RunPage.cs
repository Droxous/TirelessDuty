using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Chores;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

/// <summary>What is going on, and the list of what comes next.</summary>
internal sealed class RunPage(App app, Widgets ui, Action openDuties)
{
    private string? soundProblem;
    private readonly Picker items = new(ui, () => Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Select(x => (x.RowId, x.Name.ExtractText())));
    private readonly Picker spells = new(ui, () => BlueMagic.Spells.Select(x => (x.Id, $"{x.Number}. {x.Name}")));

    /// <summary>The highest number that a way through a variant dungeon has.</summary>
    private const int MostRoutes = 13;
    private const uint BlueMage = 36;

    public static string ModeName(EntryMode mode) => mode switch
    {
        EntryMode.Support => "Duty Support",
        EntryMode.Matched => "Real party",
        EntryMode.Trust => "Trust",
        EntryMode.Squadron => "Squadron",
        EntryMode.Variant => "Variant dungeon",
        EntryMode.Lesson => "Hall of the Novice",
        EntryMode.Crucible => "Crucible",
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
        ui.SectionTitle("When everything is done");
        this.DrawEnd();
        this.DrawLog();
    }

    private void DrawState()
    {
        var session = app.Session;
        ui.Heading(session.IsRunning ? session.Duty?.Name ?? (session.Entry is { } entry ? app.Catalog.Name(entry) : "Tireless Duty") : "Ready when you are");
        Widgets.Wrapped(session.IsPaused ? "Paused" : session.Status, session.IsRunning ? Theme.Accent : Theme.Muted);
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
            ImGui.SameLine();
            if (ui.Button("pause", session.IsPaused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause, session.IsPaused ? "Go on" : "Pause"))
                session.Pause(!session.IsPaused);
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
        using var table = ImRaii.Table("plan", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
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

            else if (entry.IsLeveling)
            {
                var until = entry.UntilLevel;
                ImGui.SetNextItemWidth(90 * app.Scale);
                if (ImGui.InputInt("##until", ref until, 1, 10))
                {
                    plan[i] = entry with { UntilLevel = Math.Clamp(until, 0, 100) };
                    app.ConfigChanged();
                }

                ui.Tooltip("Goes on until this level. Zero counts the runs instead");
            }
            else if (entry.Mode == EntryMode.Variant)
            {
                var route = entry.Route;
                ImGui.SetNextItemWidth(90 * app.Scale);
                if (ImGui.InputInt("##route", ref route, 1, 1))
                {
                    plan[i] = entry with { Route = Math.Clamp(route, 0, MostRoutes) };
                    app.ConfigChanged();
                }

                ui.Tooltip("Which of the ways to take. Zero leaves it to the vote on the path");
            }

            ImGui.TableNextColumn();
            if (entry is not { IsLeveling: true, UntilLevel: > 0 })
            {
                var runs = entry.Runs;
                ImGui.SetNextItemWidth(90 * app.Scale);
                if (ImGui.InputInt("##runs", ref runs, 1, 5))
                {
                    plan[i] = plan[i] with { Runs = Math.Clamp(runs, 1, 999) };
                    app.ConfigChanged();
                }

                ui.Tooltip("How many times");
            }

            ImGui.TableNextColumn();
            if (ui.IconButton("gear", FontAwesomeIcon.Tshirt, entry.Gearset == 0 ? "Change the gearset before it" : $"Gearset {entry.Gearset}. Click to change", entry.Gearset == 0 ? null : Theme.Accent))
                ImGui.OpenPopup("gearset");
            using (var popup = ImRaii.Popup("gearset"))
            {
                var number = popup ? GearsetCombo.Draw(app, "Gearset", entry.Gearset) : null;
                if (number is not null)
                {
                    plan[i] = plan[i] with { Gearset = number.Value };
                    app.ConfigChanged();
                }
            }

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
        Number("is the item level to reach", rules.ItemLevel, 999, x => rules.ItemLevel = x);
        this.Toggle("Without rested experience", rules.OnlyRested, x => rules.OnlyRested = x, "Stops once there is no rested experience left.");
        this.Toggle("Leave out what is collected", rules.OnlyMissing, x => rules.OnlyMissing = x, "Skips a duty once you have all the glamour that drops there. GlamourLog has to be installed.");
        this.DrawItemGoals(rules);
        if (Player.JobId == BlueMage || rules.Spells.Count > 0)
            this.DrawSpellGoals(rules);
    }

    private void DrawItemGoals(StopRules rules)
    {
        foreach (var goal in rules.Items.ToList())
        {
            using var id = ImRaii.PushId((int)goal.Id);
            if (ui.IconButton("remove", FontAwesomeIcon.Times, "Remove"))
                this.Change(() => rules.Items.Remove(goal));
            ImGui.SameLine(0, 2 * app.Scale);
            ui.Number(this.items.Name(goal.Id), goal.Count, 1, 99999, x => this.Change(() =>
            {
                if (rules.Items.IndexOf(goal) is >= 0 and var at)
                    rules.Items[at] = goal with { Count = x };
            }), $"you have {Bags.Count(goal.Id)}");
        }

        if (this.items.Draw("items", "Stop with an item") is { } item && rules.Items.All(x => x.Id != item))
            this.Change(() => rules.Items.Add(new ItemGoal(item, 1)));
        if (rules.Items.Count > 1)
            this.Toggle("All of these items", rules.AllItems, x => rules.AllItems = x, "Off: one of them is enough.");
    }

    private void DrawSpellGoals(StopRules rules)
    {
        foreach (var spell in rules.Spells.ToList())
        {
            using var id = ImRaii.PushId((int)spell);
            if (ui.IconButton("remove", FontAwesomeIcon.Times, "Remove"))
                this.Change(() => rules.Spells.Remove(spell));
            ImGui.SameLine(0, 2 * app.Scale);
            ImGui.AlignTextToFramePadding();
            Widgets.Text(this.spells.Name(spell), BlueMagic.Knows(spell) ? Theme.Good : Theme.Text);
        }

        if (this.spells.Draw("spells", "Stop with a spell") is { } picked && !rules.Spells.Contains(picked))
            this.Change(() => rules.Spells.Add(picked));
        if (rules.Spells.Count > 1)
            this.Toggle("All of these spells", rules.AllSpells, x => rules.AllSpells = x, "Off: one of them is enough.");
    }

    private void DrawEnd()
    {
        var config = app.Config;
        ui.EnumCombo("##end", config.AtTheEnd, EndChore.NameOf, x => this.Change(() => config.AtTheEnd = x), 260 * app.Scale);
        if (config.AtTheEnd != EndAction.Nothing)
            this.Toggle("Every time", config.KeepEndAction, x => config.KeepEndAction = x, "Off: only this once, and then it goes back to doing nothing.");
        ui.Number("is the sound to play", config.EndSound, 0, GameChat.Sounds, x =>
        {
            this.Change(() => config.EndSound = x);
            if (x > 0)
                Svc.Framework.RunOnFrameworkThread(() => GameChat.Play(x));
        }, config.EndSound == 0 ? "off" : "");
        this.DrawSoundFile(config);
    }

    private void DrawSoundFile(Configuration config)
    {
        var file = config.EndSoundFile;
        ImGui.SetNextItemWidth(260 * app.Scale);
        if (ImGui.InputTextWithHint("##file", "Your own sound: a path to an MP3 or WAV", ref file, 260))
        {
            config.EndSoundFile = file.Trim().Trim('"');
            this.soundProblem = null;
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            app.ConfigChanged();
        if (config.EndSoundFile.Length == 0)
            return;
        ImGui.SameLine();
        if (ui.IconButton("listen", FontAwesomeIcon.VolumeUp, "Listen to it"))
            Svc.Framework.RunOnFrameworkThread(() => this.soundProblem = SoundFile.Play(config.EndSoundFile, config.EndSoundVolume));
        ui.Number("percent loud", config.EndSoundVolume, 1, 100, x => this.Change(() => config.EndSoundVolume = x));
        if (this.soundProblem is not null)
            Widgets.Text(this.soundProblem, Theme.Warning);
    }

    private void Toggle(string label, bool value, Action<bool> set, string help) => ui.Toggle(label, value, x => this.Change(() => set(x)), help);

    private void Change(Action change)
    {
        change();
        app.ConfigChanged();
    }

    private void DrawLog()
    {
        if (app.Session.Log.Count == 0)
            return;
        ui.SectionTitle("What happened");
        if (ui.Button("copy", FontAwesomeIcon.Copy, "Copy"))
            ImGui.SetClipboardText(string.Join(Environment.NewLine, app.Session.Log.Select(x => $"{x.Time:HH:mm:ss} {x.Text}")));
        ui.Tooltip("Everything since the start, for example to ask for help. More details are in the Dalamud log (/xllog).");
        foreach (var (time, text) in app.Session.Log.AsEnumerable().Reverse().Take(50))
        {
            Widgets.Text($"{time:HH:mm}", Theme.Faint);
            ImGui.SameLine();
            Widgets.Wrapped(text, Theme.Muted);
        }
    }
}
