using System.Globalization;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using TirelessDuty.Core;
using TirelessDuty.Crucible;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.UI;

namespace TirelessDuty;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/tirelessduty";
    private const string ShortCommand = "/td";

    private static readonly (string Option, string Description)[] Options =
    [
        ("start", "Start the list"),
        ("here", "Play the duty you are in"),
        ("stop", "Stop whatever is running"),
        ("run", $"Run a duty, for example \"{RunRequest.Example}\" \"run leveling 90\" or \"run leveling all 90\""),
        ("queue", "Only queue for a duty and accept it, for example \"queue sastasha players\""),
        ("pause", "Pause, or go on"),
        ("set", "Change a setting, for example \"set LeaveDelay 10\". Without a name it lists them"),
        ("skip", "Leave out the current step of the path"),
        ("daily", "Put today's roulettes on the list and start"),
        ("novice", "Play all lessons of the Hall of the Novice for your job. \"novice all\" for every role"),
        ("do", "Do a single chore, for example \"do repair\""),
        ("cards", "Open card packs, learn the cards and sell the others"),
        ("flag", "Walk to the flag on the map"),
        ("target", "Copy the number of your target, for a path"),
        ("board", "Show or hide the map of the Crucible"),
        ("profile", "Switch to a profile, for example \"profile Default\""),
        ("overlay", "Show or hide the small window. \"overlay lock\" and \"overlay plain\" change it"),
        ("duties", "Open the duties"),
        ("party", "Open the Party Finder page"),
        ("goals", "Open the goals"),
        ("week", "See what is left of this day and week"),
        ("chores", "Open the chores"),
        ("paths", "Open the paths"),
        ("history", "Open the history"),
        ("check", "See whether everything is ready. \"check run\" plays a dungeon to try it out"),
        ("log", "Open the log"),
        ("settings", "Open the settings"),
    ];

    private readonly WindowSystem windows = new("TirelessDuty");
    private readonly App app;
    private readonly MainWindow main;
    private readonly PathDrawing drawing;
    private readonly bool ownsShortCommand;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        this.app = new App();
        this.main = new MainWindow(this.app);
        this.windows.AddWindow(this.main);
        this.windows.AddWindow(new Overlay(this.app, this.OpenMain));
        this.windows.AddWindow(new BoardWindow(this.app));
        this.drawing = new PathDrawing(this.app);
        this.app.OpenRequested += this.OpenMain;
        // The plugin may be loaded after the login.
        this.main.IsOpen = this.app.Config.OpenAtLogin && Svc.ClientState.IsLoggedIn;

        Svc.Commands.AddHandler(Command, new CommandInfo(this.OnCommand)
        {
            HelpMessage = Language.Of("Open or close Tireless Duty.") + "\n" + string.Join("\n", Options.Select(x => $"{Command} {x.Option} → {Language.Of(x.Description)}")),
        });

        // The short form is a convenience only, another plugin may own it already.
        this.ownsShortCommand = !Svc.Commands.Commands.ContainsKey(ShortCommand);
        if (this.ownsShortCommand)
            Svc.Commands.AddHandler(ShortCommand, new CommandInfo(this.OnCommand) { HelpMessage = Language.Of($"Short for {Command}.") });

        pluginInterface.UiBuilder.Draw += this.windows.Draw;
        pluginInterface.UiBuilder.Draw += this.drawing.Draw;
        pluginInterface.UiBuilder.OpenMainUi += this.OpenMain;
        pluginInterface.UiBuilder.OpenConfigUi += this.OpenSettings;
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= this.drawing.Draw;
        Svc.PluginInterface.UiBuilder.Draw -= this.windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= this.OpenMain;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= this.OpenSettings;
        Svc.Commands.RemoveHandler(Command);
        if (this.ownsShortCommand)
            Svc.Commands.RemoveHandler(ShortCommand);
        this.windows.RemoveAllWindows();
        SoundFile.Stop();
        this.app.Dispose();
    }

    private void OpenMain() => this.main.Open(Page.Run);

    private void OpenSettings() => this.main.Open(Page.Settings);

    private static void Say(string text) => Chat.Say(text);

    private void DoChore(string name)
    {
        // Numbers would be read as chores, too.
        if (!Enum.TryParse<ChoreKind>(name, true, out var kind) || !Enum.IsDefined(kind) || int.TryParse(name, out _))
            Say($"There are the chores {string.Join(", ", Enum.GetNames<ChoreKind>()).ToLowerInvariant()}.");
        else if (this.app.Session.Do(kind) is { } problem)
            Say(problem);
    }

    private void ChangeSetting(string text)
    {
        var parts = text.Split(' ', 2, StringSplitOptions.TrimEntries);
        if (parts[0].Length == 0)
        {
            foreach (var line in SettingText.List(Profiles.Settings, this.app.Config))
                Say(line);
            return;
        }

        try
        {
            Say(SettingText.Set(Profiles.Settings, this.app.Config, parts[0], parts.Length > 1 ? parts[1] : ""));
            this.app.ConfigChanged();
        }
        catch (FormatException e)
        {
            Chat.Complain(e.Message);
        }
    }

    private void ChangeOverlay(string how)
    {
        var config = this.app.Config;
        switch (how.ToLowerInvariant())
        {
            case "":
                config.ShowOverlay = !config.ShowOverlay;
                break;
            case "lock":
                config.OverlayLocked = !config.OverlayLocked;
                break;
            case "plain":
                config.OverlayPlain = !config.OverlayPlain;
                break;
            default:
                Chat.Complain("There are \"overlay\", \"overlay lock\" and \"overlay plain\".");
                return;
        }

        this.app.ConfigChanged();
    }

    private void RunDuty(string wanted, SessionOptions? how = null)
    {
        try
        {
            if (this.app.Session.Start([RunRequest.Read(wanted, this.app.Catalog.Duties)], this.app.Config.Rules, how) is { } problem)
                Chat.Complain(problem);
        }
        catch (FormatException e)
        {
            Chat.Complain(e.Message);
        }
    }

    private string? WalkToFlag()
    {
        if (this.app.Session.IsRunning)
            return "Stop what is running first.";
        // Tireless Navigation says itself what it does about the flag.
        return this.app.Navigation.FindProblem() ?? (Svc.Commands.ProcessCommand("/tln moveflag") ? null : "Tireless Navigation doesn't answer.");
    }

    private void OnCommand(string command, string arguments)
    {
        var parts = arguments.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        var value = parts.Length > 1 ? parts[1] : "";
        switch (parts[0].ToLowerInvariant())
        {
            case "":
                this.main.Toggle();
                break;
            case "start":
                this.app.StartPlan();
                break;
            case "here":
                this.app.StartHere();
                break;
            case "stop":
                this.app.TimedStart.Cancel();
                this.app.Session.Stop(Session.ByPlayer);
                break;
            case "daily":
                this.app.AddDailyRoulettes();
                this.app.StartPlan();
                break;
            case "novice":
                var lessons = this.app.Catalog.LessonPlan(value != "all");
                if (this.app.Session.Start(lessons, new StopRules()) is { } lessonProblem)
                    Chat.Complain(lessonProblem);
                break;
            case "pause":
                this.app.Session.Pause(!this.app.Session.IsPaused);
                break;
            case "run":
                this.RunDuty(value);
                break;
            case "queue":
                this.RunDuty(value, new SessionOptions { Bare = true, OnlyQueue = true });
                break;
            case "set":
                this.ChangeSetting(value);
                break;
            case "skip":
                if (this.app.Session.PathDriver is { } driver)
                    driver.Skip();
                else
                    Say("There is no path to skip a step of.");
                break;
            case "cards":
                if (this.app.Session.Do([ChoreKind.Coffers, ChoreKind.UseCards, ChoreKind.SellCards]) is { } unable)
                    Say(unable);
                break;
            case "flag":
                if (this.WalkToFlag() is { } blocked)
                    Say(blocked);
                break;
            case "target":
                if (Svc.Targets.Target is { } target)
                {
                    ImGui.SetClipboardText(target.BaseId.ToString(CultureInfo.InvariantCulture));
                    Say($"{target.Name}: {target.BaseId}, copied.");
                }
                else
                {
                    Say("Target something first.");
                }

                break;
            case "board":
                this.app.Config.Crucible.ShowBoard = !this.app.Config.Crucible.ShowBoard;
                this.app.ConfigChanged();
                break;
            case "do":
                this.DoChore(value);
                break;
            case "profile":
                if (this.app.Profiles.Names.FirstOrDefault(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)) is { } profile)
                    Say(this.app.UseProfile(profile) ?? $"Using the profile {profile}.");
                else
                    Say($"There are the profiles {string.Join(", ", this.app.Profiles.Names)}.");
                break;
            case "overlay":
                this.ChangeOverlay(value);
                break;
            case "duties":
                this.main.Open(Page.Duties);
                break;
            case "party":
                this.main.Open(Page.Party);
                break;
            case "goals":
                this.main.Open(Page.Goals);
                break;
            case "week":
                this.main.Open(Page.Week);
                break;
            case "chores":
                this.main.Open(Page.Chores);
                break;
            case "history":
                this.main.Open(Page.History);
                break;
            case "check":
                this.main.Open(Page.Check);
                if (value.Equals("run", StringComparison.OrdinalIgnoreCase) && this.app.CheckUp.Start() is { } unready)
                    Say(unready);
                break;
            case "log":
                this.main.Open(Page.Log);
                break;
            case "paths":
                this.main.Open(Page.Paths);
                break;
            case "settings":
                this.OpenSettings();
                break;
            default:
                Chat.Complain($"Unknown option. Try {string.Join(", ", Options.Select(x => x.Option))}.");
                break;
        }
    }
}
