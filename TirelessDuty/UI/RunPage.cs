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
internal sealed class RunPage(App app, Widgets ui, Action openDuties, Action openLog)
{
    private string? soundProblem;
    private readonly Dictionary<(bool IsRoulette, uint Id), List<WaitTime>> waits = [];
    private int waitsFor;
    private Forecast? forecast;
    private DateTime forecastAt;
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
        EntryMode.DeepDungeon => "Deep dungeon",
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
        ui.SectionTitle("When to start by itself");
        this.DrawTimer();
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
                session.Stop(Session.ByPlayer);
            ImGui.SameLine();
            if (ui.Button("pause", session.IsPaused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause, session.IsPaused ? "Go on" : "Pause"))
                session.Pause(!session.IsPaused);
            if (session.Plan is { } plan)
            {
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                Widgets.Text($"{plan.Completed} done, {plan.Failed} failed", Theme.Muted);
                if (!app.Config.Rules.Repeat)
                    this.DrawForecast(plan.Entries.Select((x, i) => (x, plan.RunsLeft(i))));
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
            Chat.Say("There is no roulette with a bonus left that you can queue for now.");
        ui.Tooltip("Puts every roulette on the list that you can queue for and that still has its daily bonus. They are played with real players.");
        if (app.TimedStart.IsWaiting)
        {
            ImGui.SameLine();
            if (ui.Button("notNow", FontAwesomeIcon.Hourglass, $"Starts in {app.TimedStart.SecondsLeft} s. Not now", Theme.Warning))
                app.TimedStart.Cancel();
        }

        if (problem is not null && app.Config.Plan.Count > 0)
            Widgets.Wrapped(problem, Theme.Warning);
        if (!app.Config.Rules.Repeat)
            this.DrawForecast(app.Config.Plan.Select(x => (x, Math.Max(x.Runs, 1))));
        if (app.Config.Plan.Any(x => x.Mode == EntryMode.Matched))
            Widgets.Wrapped("The list has duties with real players. Stay at the keyboard: they notice when nobody is there.", Theme.Warning);
    }

    private void DrawForecast(IEnumerable<(PlanEntry Entry, int Runs)> left)
    {
        // Going through the whole history on every frame would be a waste.
        if (DateTime.UtcNow - this.forecastAt > TimeSpan.FromSeconds(2))
        {
            this.forecast = Forecast.Of(left, app.History.Runs);
            this.forecastAt = DateTime.UtcNow;
        }

        if (this.forecast is { Time.TotalMinutes: >= 1 } known)
        {
            var more = known.IsOpen || known.Unknown > 0 ? ", and what isn't known yet" : "";
            Widgets.Text($"Usually takes {(known.Time.TotalHours >= 1 ? $"{(int)known.Time.TotalHours} h " : "")}{known.Time.Minutes} min{more}", Theme.Muted);
            ui.Tooltip("From your last runs of the same duties, with the time in the queue but without the chores in between.");
        }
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
        ImGui.TableSetupColumn(Language.Of("name"), ImGuiTableColumnFlags.WidthStretch);

        (int From, int To)? move = null;
        int? remove = null;
        for (var i = 0; i < plan.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var entry = plan[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            var isCurrent = app.Session.IsRunning && ReferenceEquals(app.Session.Plan?.Current, entry);
            Widgets.Text(app.Catalog.Name(entry), isCurrent ? Theme.Accent : Theme.Text);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Widgets.Text(ModeName(entry.Mode), Theme.Muted);
            if (entry.Mode == EntryMode.Matched && this.DescribeWait(entry) is { } wait)
                ui.Tooltip(wait);
            if (entry.UntilItem > 0 || entry.UntilCollected)
                Widgets.Text(entry.UntilCollected ? "until all is collected" : entry.UntilCount > 1 ? $"until you have {entry.UntilCount} {this.items.Name(entry.UntilItem)}" : $"until you have {this.items.Name(entry.UntilItem)}", Theme.Accent);

            ImGui.TableNextColumn();
            if (entry.IsRoulette)
            {
                var bonus = entry.OnlyForBonus;
                if (ImGui.Checkbox(Language.Of("bonus only"), ref bonus))
                {
                    plan[i] = entry with { OnlyForBonus = bonus };
                    app.ConfigChanged();
                }

                ui.Tooltip("Left out once today's bonus is earned");
                ImGui.SameLine();
                var asNeeded = entry.AsNeeded;
                if (ImGui.Checkbox(Language.Of("role in need"), ref asNeeded))
                {
                    plan[i] = plan[i] with { AsNeeded = asNeeded, Gearset = 0 };
                    app.ConfigChanged();
                }

                ui.Tooltip("Changes to your best gearset with the role that gets the extra reward at that moment. When none fits, you stay as you are");
            }

            else if (entry.IsLeveling)
            {
                var until = entry.UntilLevel;
                ImGui.SetNextItemWidth(90 * app.Scale);
                if (ImGui.InputInt("##until", ref until, 1, 10))
                {
                    plan[i] = entry with { UntilLevel = Math.Clamp(until, entry.AllJobs ? Leveling.FirstLevel + 1 : 0, 100) };
                    app.ConfigChanged();
                }

                ui.Tooltip("Goes on until this level. Zero counts the runs instead");
                if (entry.AllJobs)
                {
                    ImGui.SameLine();
                    var isOneByOne = entry.Order == JobOrder.HighestFirst;
                    if (ImGui.Checkbox(Language.Of("one by one"), ref isOneByOne))
                    {
                        plan[i] = plan[i] with { Order = isOneByOne ? JobOrder.HighestFirst : JobOrder.LowestFirst };
                        app.ConfigChanged();
                    }

                    ui.Tooltip("On: finishes one job after the other, starting with the highest. Off: always the lowest job, so that all grow together");
                }
            }
            else if (entry.Mode == EntryMode.Crucible)
            {
                ImGui.SetNextItemWidth(130 * app.Scale);
                using var lists = ImRaii.Combo("##list", Language.Of(entry.Favorites.Length == 0 ? "List in use" : entry.Favorites));
                if (lists)
                {
                    foreach (var name in app.Config.Crucible.ListNames.Prepend("").ToList())
                    {
                        if (!ImGui.Selectable(Language.Of(name.Length == 0 ? "List in use" : name), name == entry.Favorites))
                            continue;
                        plan[i] = entry with { Favorites = name };
                        app.ConfigChanged();
                    }
                }
            }
            else if (DeepDungeonFloors.RangeOf(entry) is { } floors)
            {
                var last = floors.To.Last;
                ImGui.SetNextItemWidth(90 * app.Scale);
                if (ImGui.InputInt("##floor", ref last, DeepDungeon.SetSize, DeepDungeon.SetSize))
                {
                    plan[i] = entry with { LastFloor = Math.Clamp(last, floors.From.Last, floors.From.Dungeon.LastFloor) };
                    app.ConfigChanged();
                }

                ui.Tooltip("Goes on until this floor, ten by ten");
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
            if (!entry.EndsWithGoal)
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
            if (entry.AllJobs || entry.AsNeeded)
                Widgets.Text("best", Theme.Faint);
            else if (ui.IconButton("gear", FontAwesomeIcon.Tshirt, entry.Gearset == 0 ? "Change the gearset before it" : $"Gearset {entry.Gearset}. Click to change", entry.Gearset == 0 ? null : Theme.Accent))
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

    /// <summary>What to expect from the queue, or null when that isn't known yet.</summary>
    private string? DescribeWait(PlanEntry entry)
    {
        if (this.waitsFor != app.History.Runs.Count)
        {
            this.waits.Clear();
            this.waitsFor = app.History.Runs.Count;
        }

        if (!this.waits.TryGetValue((entry.IsRoulette, entry.Id), out var times))
            this.waits[(entry.IsRoulette, entry.Id)] = times = WaitTimes.Of(app.History.Runs, entry.IsRoulette, entry.Id, TimeZoneInfo.Local);
        if (times.Count == 0)
            return null;
        var now = WaitTimes.Now(times, Player.Role, DateTime.Now) is { } usual ? $"At this time you usually wait {Minutes(usual.Average)} with your job. " : "";
        return $"{now}The shortest so far: {Minutes(times[0].Average)} as {HistoryPage.RoleName(times[0].Role).ToLowerInvariant()}, {times[0].From} to {times[0].To} o'clock.";
    }

    private static string Minutes(TimeSpan time) => $"{Math.Max(Math.Round(time.TotalMinutes), 1):0} min";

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
        this.Toggle("With this week's tomestones", rules.WeeklyTomestones, x => rules.WeeklyTomestones = x, "Stops once you have as many limited tomestones as you can get in a week.");
        if (Player.WeeklyTomestones is { Most: > 0 } week)
        {
            ImGui.SameLine();
            Widgets.Text($"{week.Have} of {week.Most}", Theme.Faint);
        }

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
            }), $"you have {Bags.CountWithWorn(goal.Id)}");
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

    private void DrawTimer()
    {
        var timer = app.Config.Timer;
        ui.Toggle("Start the list every day", timer.On, x => this.ChangeTimer(() => timer.On = x),
            "When you are in the game and nothing else is going on. You get a warning half a minute before. Duties with real players are left out, since nobody may be at the keyboard.");
        if (!timer.On)
            return;
        ui.Number("hour", timer.Minute / 60, 0, 23, x => this.ChangeTimer(() => timer.Minute = (x * 60) + (timer.Minute % 60)));
        ImGui.SameLine();
        ui.Number("minute", timer.Minute % 60, 0, 59, x => this.ChangeTimer(() => timer.Minute = (timer.Minute / 60 * 60) + x));
        ImGui.SameLine();
        if (ui.Button("reset", FontAwesomeIcon.Sun, "After the daily reset"))
            this.ChangeTimer(() => timer.Minute = StartTimer.DailyReset(TimeZoneInfo.Local, DateTime.Today));
        ui.Tooltip("When the daily bonuses come back, by the clock of this computer.");
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            if (day != DayOfWeek.Sunday)
                ImGui.SameLine();
            if (!ui.Chip(day.ToString()[..3], null, timer.Days.Count == 0 || timer.Days.Contains(day), Theme.Accent))
                continue;
            this.ChangeTimer(() =>
            {
                // An empty choice stands for all of them.
                if (timer.Days.Count == 0)
                    timer.Days = [.. Enum.GetValues<DayOfWeek>()];
                if (!timer.Days.Remove(day))
                    timer.Days.Add(day);
                if (timer.Days.Count == 7)
                    timer.Days = [];
            });
        }

        if (app.Config.Plan.Count > 0 && TimedStart.Entries(app.Config.Plan).Count == 0)
            Widgets.Wrapped("Everything on the list is with real players, so there is nothing to start by itself.", Theme.Warning);
    }

    private void ChangeTimer(Action change)
    {
        app.TimedStart.Changed();
        this.Change(change);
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
        if (ImGui.InputTextWithHint("##file", Language.Of("Your own sound: a path to an MP3 or WAV"), ref file, 260))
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
        // Everything before belongs to an earlier start.
        var lines = app.Session.Log.Lines.SkipWhile(x => x.Time < app.Session.StartedAt).ToList();
        if (lines.Count == 0)
            return;
        ui.SectionTitle("What happened");
        if (ui.Button("copy", FontAwesomeIcon.Copy, "Copy"))
            ImGui.SetClipboardText(string.Join(Environment.NewLine, lines));
        ui.Tooltip("Everything since the start, for example to ask for help. More details are in the Dalamud log (/xllog).");
        ImGui.SameLine();
        if (ui.Button("log", FontAwesomeIcon.List, "Open the log"))
            openLog();
        foreach (var line in lines.AsEnumerable().Reverse().Take(15))
        {
            Widgets.Text($"{line.Time:HH:mm}", Theme.Faint);
            ImGui.SameLine();
            Widgets.Wrapped(line.Text, line.IsProblem ? Theme.Warning : Theme.Muted);
        }
    }
}
