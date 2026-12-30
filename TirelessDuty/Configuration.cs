using Dalamud.Configuration;
using TirelessDuty.Chores;
using TirelessDuty.Core;
using TirelessDuty.Crucible;
using TirelessDuty.DeepDungeons;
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

    /// <summary>Last, because the settings store numbers.</summary>
    TirelessCombat,
}

/// <summary>Whom to attack first. The numbers are Wrath Combo's.</summary>
public enum Targeting
{
    Mine = 0,
    HighestMax = 1,
    LowestMax = 2,
    HighestCurrent = 3,
    LowestCurrent = 4,
    Nearest = 6,
    Furthest = 7,
}

public enum LootRoll
{
    Nothing,
    Need,
    Greed,
    Pass,
}

public enum WhenSpokenTo
{
    Nothing,
    TellMe,
    Pause,
}

/// <summary>Belongs to this computer, so a profile leaves it alone.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class SharedAttribute : Attribute;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    private const int Newest = 2;
    private const int LootWithinAtFirst = 25;

    [Shared]
    public int Version { get; set; } = Newest;

    /// <summary>The name of the profile in use.</summary>
    [Shared]
    public string Profile { get; set; } = "Default";

    /// <summary>Which profile a character starts with, by its content id.</summary>
    [Shared]
    public Dictionary<ulong, string> ProfileOf { get; set; } = [];

    /// <summary>Their names in the language of the game, for the choice of a party.</summary>
    [Shared]
    public List<string> KnownScions { get; set; } = [];

    [Shared]
    public bool OpenAtLogin { get; set; }

    /// <summary>The small window keeps its lower edge when its height changes.</summary>
    [Shared]
    public bool OverlayGrowsUp { get; set; }

    [Shared]
    public bool ShowOverlay { get; set; }

    [Shared]
    public bool OverlayOnlyWhenRunning { get; set; } = true;

    [Shared]
    public bool OverlayLocked { get; set; }

    [Shared]
    public bool OverlayPlain { get; set; }

    [Shared]
    public bool OverlayChores { get; set; }

    [Shared]
    public bool KeepHistory { get; set; } = true;

    /// <summary>Where the leader of a team is.</summary>
    [Shared]
    public string TeamAddress { get; set; } = "127.0.0.1";

    [Shared]
    public int TeamPort { get; set; } = 17160;

    /// <summary>The same for the whole team.</summary>
    [Shared]
    public string TeamPassword { get; set; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));

    /// <summary>Whether a leader lets other computers in.</summary>
    [Shared]
    public bool TeamFromOutside { get; set; }

    /// <summary>How many steps of the path are drawn into the world. Zero draws nothing.</summary>
    [Shared]
    public int DrawSteps { get; set; }

    /// <summary>A webhook of the player's own Discord server, or empty. Whoever knows it can write there, so it never leaves this computer.</summary>
    [Shared]
    public string Webhook { get; set; } = "";

    [Shared]
    public DateTime LastTimedStart { get; set; }

    public StartTimer Timer { get; set; } = new();

    public List<PlanEntry> Plan { get; set; } = [];

    public StopRules Rules { get; set; } = new();

    public bool AutoAccept { get; set; } = true;

    public TrustChoice Trust { get; set; } = TrustChoice.Game;

    /// <summary>The Scions the player picked, by the names the game gives them.</summary>
    public List<string> TrustMembers { get; set; } = [];

    /// <summary>Takes the lowest of the squadron along, instead of whoever is picked in its window.</summary>
    public bool LevelSquadron { get; set; } = true;

    public CrucibleSettings Crucible { get; set; } = new();

    public PartySettings Parties { get; set; } = new();

    public DeepDungeonSettings DeepDungeon { get; set; } = new();

    public int AcceptDelay { get; set; } = 3;

    /// <summary>In minutes. Zero waits as long as it takes.</summary>
    public int LongestWait { get; set; }

    public bool LeadAsTank { get; set; } = true;

    /// <summary>Seconds a tank waits in an arena before the pull, so that the others are ready.</summary>
    public int PullDelay { get; set; } = 20;

    /// <summary>Seconds between the end of a duty with other players and leaving it.</summary>
    public int LeaveDelay { get; set; } = 15;

    public bool Leave { get; set; } = true;

    /// <summary>Seconds before leaving a finished duty without strangers.</summary>
    public int OwnLeaveDelay { get; set; } = 3;

    public bool Loot { get; set; } = true;

    public bool OnlyBossLoot { get; set; }

    /// <summary>What LazyLoot is asked to roll in a duty with others.</summary>
    public LootRoll Roll { get; set; }

    /// <summary>What to do when another player writes.</summary>
    public WhenSpokenTo WhenSpokenTo { get; set; } = WhenSpokenTo.TellMe;

    /// <summary>Tireless Navigation turns the camera while something is running.</summary>
    public bool TurnCamera { get; set; }

    /// <summary>How far to go for a coffer that isn't on the path.</summary>
    public int LootWithin { get; set; } = LootWithinAtFirst;

    public bool WallToWall { get; set; }

    /// <summary>The jobs that pull that much. Empty for all of them.</summary>
    public HashSet<uint> WallToWallJobs { get; set; } = [];

    /// <summary>Whether that also goes for an unrestricted party, without asking for the job.</summary>
    public bool UnrestrictedWallToWall { get; set; } = true;

    /// <summary>Seconds without getting anywhere, after which another way is looked for.</summary>
    public int StuckAfter { get; set; } = 10;

    public int StuckReturn { get; set; } = 3;

    /// <summary>The path of a duty for a job, by territory. Job 0 is any other one.</summary>
    public Dictionary<uint, Dictionary<uint, string>> PathChoices { get; set; } = [];

    public float MeleeRange { get; set; } = 2.6f;

    public float FarRange { get; set; } = 15;

    /// <summary>Melee jobs stand behind their target when they can.</summary>
    public bool KeepBehind { get; set; } = true;

    /// <summary>Stands where Avarice says that the next attack needs it.</summary>
    public bool UseAvarice { get; set; } = true;

    public Targeting TankTargets { get; set; } = Targeting.HighestMax;

    public Targeting OtherTargets { get; set; } = Targeting.LowestCurrent;

    /// <summary>Doesn't draw the world while something is running, which saves power.</summary>
    public bool HideWorld { get; set; }

    /// <summary>Deaths after which a duty without other players is given up.</summary>
    public int MostDeaths { get; set; } = 5;

    /// <summary>Empty is the language of Dalamud.</summary>
    [Shared]
    public string Language { get; set; } = "";

    /// <summary>Asks the Duty Finder for several duties of the list at once.</summary>
    public bool QueueTogether { get; set; } = true;

    /// <summary>As the tank of a real party: pulls more while the healer copes.</summary>
    public bool PullByHealer { get; set; }

    /// <summary>The list of Artisan to work on. Zero for none.</summary>
    public int CraftList { get; set; }

    /// <summary>Plays what gave the most experience per hour so far, and not just what the level says.</summary>
    public bool LevelFastest { get; set; } = true;

    /// <summary>Puts on better gear when the next duty for the level asks for it.</summary>
    public bool GearForLevel { get; set; } = true;

    /// <summary>Buys what is missing for it from NPCs.</summary>
    public bool BuyGear { get; set; }

    /// <summary>What is played for. None of it may be sold or taken apart.</summary>
    public HashSet<uint> WantedItems() => [.. this.Plan.Select(x => x.UntilItem).Concat(this.Rules.Items.Select(x => x.Id)).Where(x => x != 0)];

    /// <summary>For one duty.</summary>
    public int MostGilForGear { get; set; } = 30000;

    /// <summary>Remembers places without a way, and how to get past them.</summary>
    public bool RepairPaths { get; set; } = true;

    /// <summary>Changes something after a defeat, and doesn't just try it again.</summary>
    public bool LearnFromDefeats { get; set; } = true;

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

    /// <summary>With fewer cards nobody goes to the Gold Saucer.</summary>
    public int SellCardsFrom { get; set; } = 1;

    /// <summary>The same for the slots that they take.</summary>
    public int SellCardStacksFrom { get; set; } = 1;

    public ShopCurrency ShopWith { get; set; } = ShopCurrency.Tomestones;

    /// <summary>The list of Tireless Shopper that is bought.</summary>
    public Guid ShopList { get; set; }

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

    /// <summary>A sound file to play instead, or empty.</summary>
    public string EndSoundFile { get; set; } = "";

    public int EndSoundVolume { get; set; } = 50;

    public bool AnswerForAutoDuty { get; set; } = true;

    public bool OthersMayMatch { get; set; }

    public static Configuration Load()
    {
        try
        {
            var config = Svc.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
            ChoreList.Complete(config.Chores);
            config.Upgrade(config.Version);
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

    /// <summary>Brings settings up to date that were saved by an earlier version.</summary>
    public void Upgrade(int from)
    {
        // A coffer beside the path used to be left alone, unless someone found the setting.
        if (from < 2 && this.LootWithin == 0)
            this.LootWithin = LootWithinAtFirst;
        this.Version = Newest;
    }

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
