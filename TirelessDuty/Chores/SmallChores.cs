using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Commands such as "/junkaway desynth". They don't say when they are done, so the character has to be idle for a while.</summary>
internal sealed class CommandChore(Configuration config, Navigation navigation, JunkAway junkAway) : Chore
{
    private const double Limit = 600;

    private static readonly TimeSpan Calm = TimeSpan.FromSeconds(4);

    public override string Title => "Send commands";

    public override string Description => "Those of other plugins, one after the other. The next one follows once you are idle.";

    public override bool WorksInQueue => true;

    public override bool IsNeeded() => this.Commands().Any();

    public override IEnumerable<Step> Run()
    {
        foreach (var command in this.Commands().ToList())
        {
            this.Status = $"Tidying up with {command}";
            if (!Svc.Commands.ProcessCommand(command))
                throw new RoutineException($"No plugin knows {command}.");
            DateTime? idle = null;
            yield return Step.Until(() =>
            {
                idle = !Player.IsLoading && Player.IsReady && !navigation.IsUsedByOthers && !junkAway.IsBusy ? idle ?? DateTime.UtcNow : null;
                return DateTime.UtcNow - idle >= Calm;
            }, Limit);
        }
    }

    private IEnumerable<string> Commands() => config.Commands.Select(x => x.Trim()).Where(x => x.Length > 1);
}

internal sealed class WaitChore(Configuration config) : Chore
{
    public override string Title => "Take a break";

    public override string Description => "Waits a while, with a bit of chance so that it isn't always the same.";

    public override bool IsNeeded() => config.BreakSeconds > 0;

    public override IEnumerable<Step> Run()
    {
        var length = config.BreakSeconds + (Random.Shared.NextDouble() * Math.Max(config.BreakExtraSeconds, 0));
        this.Status = $"Taking a break of {length / 60:0.#} min";
        yield return Step.Wait(length);
    }
}

internal sealed class HomeChore(Configuration config, Errands errands) : Chore
{
    public override string Title => "Go home";

    public override string Description => "To an inn, your apartment or house, the Free Company's house or the barracks.";

    public override string? FindProblem() => Errands.FindProblem(config.Home);

    public override bool IsNeeded() => config.Home != Home.None;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Going home";
        yield return errands.GoHome(config.Home);
    }
}
