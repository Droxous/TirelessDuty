using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Every chore there is.</summary>
internal sealed class ChoreBook(Configuration config, Errands errands, Navigation navigation)
{
    private readonly Dictionary<ChoreKind, Chore> chores = new()
    {
        [ChoreKind.Repair] = new RepairChore(config, errands),
        [ChoreKind.Commands] = new CommandChore(config, navigation),
        [ChoreKind.Wait] = new WaitChore(config),
        [ChoreKind.Home] = new HomeChore(config, errands),
    };

    public Chore? this[ChoreKind kind] => this.chores.GetValueOrDefault(kind);

    public Queue<Chore> Due(ChoreTime time, int runs) =>
        new(ChoreList.Due(config.Chores, time, runs).Select(x => this[x]).OfType<Chore>());
}
