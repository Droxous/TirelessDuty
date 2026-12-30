using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Every chore there is.</summary>
internal sealed class ChoreBook
{
    private readonly Configuration config;
    private readonly Dictionary<ChoreKind, Chore> chores;

    public ChoreBook(Configuration config, Errands errands, Navigation navigation)
    {
        this.config = config;
        this.Crafts = new CraftChore(config, new Artisan(), errands);
        var retainer = new AutoRetainer();
        var junkAway = new JunkAway();
        this.chores = new Dictionary<ChoreKind, Chore>
        {
            [ChoreKind.Coffers] = new CofferChore(config, errands),
            [ChoreKind.Gear] = new GearChore(config, new Gearsetter(), new Stylist()),
            [ChoreKind.Repair] = new RepairChore(config, errands),
            [ChoreKind.Materia] = new MateriaChore(errands),
            [ChoreKind.Desynth] = new DesynthChore(config, errands),
            [ChoreKind.UseCards] = new UseCardsChore(errands),
            [ChoreKind.SellCards] = new SellCardsChore(config, errands),
            [ChoreKind.Armoire] = new StoreChore(errands, this.Glamour, true),
            [ChoreKind.Dresser] = new StoreChore(errands, this.Glamour, false),
            [ChoreKind.Deliver] = new DeliverChore(config, errands, retainer),
            [ChoreKind.Shop] = new ShopChore(config, this.Shopper, new Knightshopper()),
            [ChoreKind.Retainers] = new RetainerChore(config, errands, retainer),
            [ChoreKind.OtherCharacters] = new OtherCharactersChore(config, retainer, new Lifestream()),
            [ChoreKind.Discard] = new DiscardChore(errands, retainer),
            [ChoreKind.Commands] = new CommandChore(config, navigation, junkAway),
            [ChoreKind.SellJunk] = new SellJunkChore(errands, junkAway),
            [ChoreKind.Wait] = new WaitChore(config),
            [ChoreKind.Home] = new HomeChore(config, errands),
            [ChoreKind.Eat] = new EatChore(config, errands),
            [ChoreKind.Craft] = this.Crafts,
        };
    }

    public GlamourLog Glamour { get; } = new();

    public CraftChore Crafts { get; }

    public TirelessShopper Shopper { get; } = new();

    public Chore this[ChoreKind kind] => this.chores[kind];

    public Queue<Chore> Due(ChoreTime time, int runs) => new(ChoreList.Due(this.config.Chores, time, runs, Player.FreeSlots).Select(x => this[x]));
}
