using Dalamud.Configuration;
using TirelessDuty.Chores;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Plugins;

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

    public TrustChoice Trust { get; set; } = TrustChoice.Game;

    /// <summary>The Scions the player picked, by the names the game gives them.</summary>
    public List<string> TrustMembers { get; set; } = [];

    /// <summary>Takes the lowest of the squadron along, instead of whoever is picked in its window.</summary>
    public bool LevelSquadron { get; set; } = true;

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

    /// <summary>What to do outside of duties, in this order.</summary>
    public List<ChoreSetting> Chores { get; set; } = [];

    public int RepairBelow { get; set; } = 30;

    public RepairChoice RepairWith { get; set; }

    /// <summary>Commands of other plugins, one after the other.</summary>
    public List<string> Commands { get; set; } = [];

    public GearSource GearFrom { get; set; }

    /// <summary>The gearset to open coffers with. Zero keeps the one that is worn.</summary>
    public int CofferGearset { get; set; }

    /// <summary>Items that stay closed.</summary>
    public HashSet<uint> KeptCoffers { get; set; } = [];

    public DesynthRules Desynth { get; set; } = new();

    public bool DesynthArmoury { get; set; }

    public DeliverWith DeliverWith { get; set; }

    /// <summary>Uses the Grand Company's aetheryte tickets.</summary>
    public bool UseTickets { get; set; }

    public int SellCardsFrom { get; set; } = 1;

    public ShopCurrency ShopWith { get; set; } = ShopCurrency.Tomestones;

    /// <summary>The city with the summoning bell to use. Zero is the one at home.</summary>
    public uint BellTerritory { get; set; }

    public Home BellHome { get; set; } = Home.Inn;

    /// <summary>In minutes. A retainer who is back that soon is waited for.</summary>
    public int RetainerWait { get; set; }

    public MultiMode OthersDo { get; set; } = MultiMode.Everything;

    public List<Consumable> Consumables { get; set; } = [];

    /// <summary>In minutes. With less left of it, something is eaten again.</summary>
    public int ConsumeBelow { get; set; } = 20;

    public int BreakSeconds { get; set; } = 60;

    public int BreakExtraSeconds { get; set; } = 60;

    public Home Home { get; set; } = Home.Inn;

    public EndAction AtTheEnd { get; set; }

    /// <summary>Whether that stays for the next time, too.</summary>
    public bool KeepEndAction { get; set; }

    /// <summary>One of the sounds of the chat, or zero.</summary>
    public int EndSound { get; set; }

    public bool AnswerForAutoDuty { get; set; } = true;

    public bool OthersMayMatch { get; set; }

    public static Configuration Load()
    {
        try
        {
            var config = Svc.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
            ChoreList.Complete(config.Chores);
            return config;
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "The settings can't be read, so the defaults are used");
            var fresh = new Configuration();
            ChoreList.Complete(fresh.Chores);
            return fresh;
        }
    }

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
