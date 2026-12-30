using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Works on a list of Artisan, and goes on with it the next time when something came in between.</summary>
internal sealed class CraftChore(Configuration config, Artisan artisan, Errands errands) : Chore
{
    private const double Limit = 6 * 3600;

    /// <summary>The list that was finished. It isn't crafted again until another one is picked or the game is restarted.</summary>
    private int done;

    /// <summary>The list that something came in between of, or zero.</summary>
    private int halfDone;

    public override string Title => "Craft";

    public override string Description => "Lets Artisan work on one of your lists, once. It is made for the queue: when the duty is ready it stops, and the next time it goes on.";

    public override bool WorksInQueue => true;

    public Dictionary<int, string> Lists => artisan.Lists;

    /// <summary>The same list may be crafted once more.</summary>
    public void Again() => this.done = 0;

    public bool IsDone => this.done == config.CraftList && this.done != 0;

    public override string? FindProblem() => !artisan.IsAvailable ? "Artisan isn't installed." : config.CraftList == 0 ? "Pick a list first." : null;

    public override bool IsNeeded() => config.CraftList != this.done;

    public override IEnumerable<Step> Run()
    {
        yield return errands.GetReady();
        this.Status = "Crafting";
        try
        {
            var list = config.CraftList;
            if (this.halfDone == list && artisan.IsStopped)
                artisan.Stop(false);
            else
                artisan.Start(list);
            this.halfDone = list;
            yield return Step.Until(() => artisan.IsRunning, 15, "Artisan didn't start the list.");
            yield return Step.Until(() => !artisan.IsRunning, Limit);
            (this.done, this.halfDone) = (list, 0);
            yield return Step.Wait(2);
        }
        finally
        {
            if (this.halfDone != 0 && artisan.IsRunning)
                artisan.Stop(true);
        }
    }
}
