using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using TirelessDuty.Core;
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
        ("pause", "Pause, or go on"),
        ("daily", "Put today's roulettes on the list and start"),
        ("do", "Do a single chore, for example \"do repair\""),
        ("profile", "Switch to a profile, for example \"profile Default\""),
        ("overlay", "Show or hide the small window"),
        ("duties", "Open the duties"),
        ("chores", "Open the chores"),
        ("paths", "Open the paths"),
        ("history", "Open the history"),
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
        this.drawing = new PathDrawing(this.app);

        Svc.Commands.AddHandler(Command, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open or close Tireless Duty.\n" + string.Join("\n", Options.Select(x => $"{Command} {x.Option} → {x.Description}")),
        });

        // The short form is a convenience only, another plugin may own it already.
        this.ownsShortCommand = !Svc.Commands.Commands.ContainsKey(ShortCommand);
        if (this.ownsShortCommand)
            Svc.Commands.AddHandler(ShortCommand, new CommandInfo(this.OnCommand) { HelpMessage = $"Short for {Command}." });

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
        this.app.Dispose();
    }

    private void OpenMain() => this.main.Open(Page.Run);

    private void OpenSettings() => this.main.Open(Page.Settings);

    private static void Say(string text) => Svc.Chat.Print(text, "Tireless Duty");

    private void DoChore(string name)
    {
        // Numbers would be read as chores, too.
        if (!Enum.TryParse<ChoreKind>(name, true, out var kind) || !Enum.IsDefined(kind) || int.TryParse(name, out _))
            Say($"There are the chores {string.Join(", ", Enum.GetNames<ChoreKind>()).ToLowerInvariant()}.");
        else if (this.app.Session.Do(kind) is { } problem)
            Say(problem);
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
                this.app.Session.Stop("Stopped.");
                break;
            case "daily":
                this.app.AddDailyRoulettes();
                this.app.StartPlan();
                break;
            case "pause":
                this.app.Session.Pause(!this.app.Session.IsPaused);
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
                this.app.Config.ShowOverlay = !this.app.Config.ShowOverlay;
                this.app.ConfigChanged();
                break;
            case "duties":
                this.main.Open(Page.Duties);
                break;
            case "chores":
                this.main.Open(Page.Chores);
                break;
            case "history":
                this.main.Open(Page.History);
                break;
            case "paths":
                this.main.Open(Page.Paths);
                break;
            case "settings":
                this.OpenSettings();
                break;
            default:
                Svc.Chat.PrintError($"Unknown option. Try {string.Join(", ", Options.Select(x => x.Option))}.", "Tireless Duty");
                break;
        }
    }
}
