using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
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
        ("daily", "Put today's roulettes on the list and start"),
        ("paths", "Open the paths"),
        ("settings", "Open the settings"),
    ];

    private readonly WindowSystem windows = new("TirelessDuty");
    private readonly App app;
    private readonly MainWindow main;
    private readonly bool ownsShortCommand;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        this.app = new App();
        this.main = new MainWindow(this.app);
        this.windows.AddWindow(this.main);

        Svc.Commands.AddHandler(Command, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open or close Tireless Duty.\n" + string.Join("\n", Options.Select(x => $"{Command} {x.Option} → {x.Description}")),
        });

        // The short form is a convenience only, another plugin may own it already.
        this.ownsShortCommand = !Svc.Commands.Commands.ContainsKey(ShortCommand);
        if (this.ownsShortCommand)
            Svc.Commands.AddHandler(ShortCommand, new CommandInfo(this.OnCommand) { HelpMessage = $"Short for {Command}." });

        pluginInterface.UiBuilder.Draw += this.windows.Draw;
        pluginInterface.UiBuilder.OpenMainUi += this.OpenMain;
        pluginInterface.UiBuilder.OpenConfigUi += this.OpenSettings;
    }

    public void Dispose()
    {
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

    private void OnCommand(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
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
