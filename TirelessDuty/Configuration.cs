using Dalamud.Configuration;
using TirelessDuty.Core;

namespace TirelessDuty;

public enum RotationChoice
{
    /// <summary>The first one that is installed.</summary>
    Automatic,
    WrathCombo,
    RotationSolver,

    /// <summary>The player fights, or another plugin that isn't controlled from here.</summary>
    None,
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public List<PlanEntry> Plan { get; set; } = [];

    public StopRules Rules { get; set; } = new();

    public bool AutoAccept { get; set; } = true;

    public int AcceptDelay { get; set; } = 3;

    /// <summary>In minutes. Zero waits as long as it takes.</summary>
    public int LongestWait { get; set; }

    public bool LeadAsTank { get; set; } = true;

    /// <summary>Seconds a tank waits in an arena before the pull, so that the others are ready.</summary>
    public int PullDelay { get; set; } = 20;

    /// <summary>Seconds between the end of a duty with other players and leaving it.</summary>
    public int LeaveDelay { get; set; } = 15;

    public bool Leave { get; set; } = true;

    public bool Loot { get; set; } = true;

    public bool WallToWall { get; set; }

    /// <summary>Deaths after which a duty without other players is given up.</summary>
    public int MostDeaths { get; set; } = 5;

    public bool LearnPaths { get; set; } = true;

    public bool UseAutoDutyPaths { get; set; } = true;

    /// <summary>File names of paths that are not to be used.</summary>
    public HashSet<string> DisabledPaths { get; set; } = [];

    public RotationChoice Rotation { get; set; }

    public bool RepairGear { get; set; } = true;

    public int RepairBelow { get; set; } = 30;

    /// <summary>Commands of other plugins, one after the other.</summary>
    public List<string> BetweenRuns { get; set; } = [];

    /// <summary>Once every this many runs.</summary>
    public int BetweenEvery { get; set; } = 1;

    public bool AnswerForAutoDuty { get; set; } = true;

    public bool OthersMayMatch { get; set; }

    public static Configuration Load()
    {
        try
        {
            return Svc.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "The settings can't be read, so the defaults are used");
            return new Configuration();
        }
    }

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
