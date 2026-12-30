using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.Chores;

public enum RepairChoice
{
    /// <summary>With Dark Matter, and at a mender when that doesn't work.</summary>
    Both,
    DarkMatter,
    Mender,
}

/// <summary>Repairs what is worn.</summary>
internal sealed class RepairChore(Configuration config, Errands errands) : Chore
{
    private const string Window = "Repair";
    private const int RepairAll = 0;

    /// <summary>Without Dark Matter nothing changes, however often it is tried.</summary>
    private const int MostTries = 4;

    /// <summary>What an NPC has to offer to be a mender.</summary>
    private const uint MendHandler = 720915;

    public override string Title => "Repair your gear";

    public override string Description => "With Dark Matter, or at the nearest mender.";

    public override bool WorksInQueue => true;

    public override bool IsNeeded() => Player.WorstGear() < config.RepairBelow;

    public override IEnumerable<Step> Run()
    {
        try
        {
            if (config.RepairWith != RepairChoice.Mender)
            {
                this.Status = "Repairing with Dark Matter";
                yield return Step.Until(() => Player.IsReady, 30, "You are busy with something else.");
                Player.OpenRepair();
                yield return Step.Until(() => GameUi.IsOpen(Window), 4);
                yield return Step.Do(this.RepairHere());
            }

            if (this.IsNeeded() && config.RepairWith != RepairChoice.DarkMatter)
            {
                this.Status = "Going to a mender";
                yield return errands.CloseWindows();
                yield return errands.TravelToMender();
                if (FindMender() is not { } mender)
                    throw new RoutineException("There is no mender here.");
                this.Status = "Repairing at the mender";
                yield return errands.Use([mender.Id], () => GameUi.IsOpen(Window), "The mender didn't open the repair window.", () => GameUi.Pick(mender.Entry));
                yield return Step.Do(this.RepairHere());
            }

            if (this.IsNeeded())
                throw new RoutineException("Your gear couldn't be repaired. Carry Dark Matter, or have gil for a mender.");
        }
        finally
        {
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private IEnumerable<Step> RepairHere()
    {
        var before = Player.WorstGear();
        for (var (i, tries) = (0, 0); i < 15 && tries < MostTries && this.IsNeeded() && GameUi.IsOpen(Window); i++)
        {
            if (!GameUi.Answer(true))
                GameUi.Send(Window, RepairAll);
            yield return Step.Until(() => !this.IsNeeded(), 1);
            var now = Player.WorstGear();
            tries = now > before || !Player.IsReady ? 0 : tries + 1;
            before = now;
        }
    }

    private static (uint Id, int Entry)? FindMender()
    {
        var npcs = Svc.Data.GetExcelSheet<ENpcBase>();
        foreach (var npc in Svc.Objects.Where(x => x.IsTargetable).OrderBy(x => System.Numerics.Vector3.Distance(x.Position, Player.Position)))
        {
            if (npc.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventNpc || npcs.GetRowOrDefault(npc.BaseId) is not { } row)
                continue;
            var entry = row.ENpcData.ToList().FindIndex(x => x.RowId == MendHandler);
            if (entry >= 0)
                return (npc.BaseId, entry);
        }

        return null;
    }
}
