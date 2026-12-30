using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

public enum GearSource
{
    /// <summary>What the game recommends.</summary>
    Game,
    Gearsetter,
    Stylist,
}

/// <summary>Puts on better gear and saves it to the gearset.</summary>
internal sealed class GearChore(Configuration config, Gearsetter gearsetter, Stylist stylist) : Chore
{
    private const string Portrait = "BannerPreview";

    public override string Title => "Wear better gear";

    public override string Description => "Puts on the best you have for your job, and saves the gearset.";

    public override string? FindProblem() => config.GearFrom switch
    {
        GearSource.Gearsetter when !Gearsetter.IsAvailable => "Gearsetter isn't installed.",
        GearSource.Stylist when !Stylist.IsAvailable => "Stylist isn't installed.",
        _ => null,
    };

    public override bool IsNeeded() => true;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Looking for better gear";
        switch (config.GearFrom)
        {
            case GearSource.Gearsetter:
                foreach (var (id, container, slot, target) in gearsetter.Recommend(Gearsets.Current))
                {
                    if (!Bags.Read([container]).Any(x => x.Slot == slot && x.Id == id))
                        continue;
                    Bags.Wear(container, slot, target);
                    yield return Step.Until(() => Bags.IsWorn(id, target), 2);
                    yield return Step.Wait(0.3);
                }

                break;
            case GearSource.Stylist:
                stylist.Update();
                yield return Step.Wait(1);
                yield return Step.Until(() => !stylist.IsBusy, 20, "Stylist didn't finish.");
                break;
            default:
                Ask();
                yield return Step.Wait(0.5);
                yield return Step.Until(HasAnswer, 5, "The game didn't recommend any gear.");
                Accept();
                yield return Step.Wait(1.5);
                break;
        }

        yield return Step.Until(() => Player.IsReady, 10);
        Gearsets.Save();
        // The game wants to renew the portrait of a changed gearset.
        yield return Step.Until(() => GameUi.IsOpen(Portrait), 2);
        if (GameUi.IsOpen(Portrait))
        {
            GameUi.Send(Portrait, 0);
            yield return Step.Until(() => !GameUi.IsOpen(Portrait), 5);
            GameUi.Close(Portrait);
        }
    }

    private static unsafe void Ask() => RecommendEquipModule.Instance()->SetupForClassJob((byte)Player.JobId);

    private static unsafe bool HasAnswer() => !RecommendEquipModule.Instance()->IsUpdating;

    private static unsafe void Accept() => RecommendEquipModule.Instance()->EquipRecommendedGear();
}

/// <summary>Turns fully bonded gear into materia. The gear stays.</summary>
internal sealed class MateriaChore(Errands errands) : Chore
{
    private const string Window = "Materialize";
    private const string Dialog = "MaterializeDialog";
    private const uint UnlockQuest = 66174;
    private const int Categories = 7;
    private const int PickCategory = 1;
    private const int PickItem = 2;

    public override string Title => "Extract materia";

    public override string Description => "From gear that is fully bonded. You keep the gear.";

    public override bool WorksInQueue => true;

    public override string? FindProblem() => Catalog.IsQuestDone(UnlockQuest) ? null : "Extracting materia isn't unlocked yet.";

    public override bool IsNeeded() => Bags.CountBonded() > 0 && Player.FreeSlots > 0;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Extracting materia";
        try
        {
            yield return errands.GetReady();
            Player.OpenMateria();
            yield return Step.Until(() => GameUi.IsOpen(Window), 5, "The window for materia didn't open.");
            for (var category = 0; category < Categories && Bags.CountBonded() > 0; category++)
            {
                GameUi.Send(Window, PickCategory, category);
                yield return Step.Wait(0.6);

                // The ones that are ready come first. For any other the question doesn't come up.
                while (Player.FreeSlots > 0 && Bags.CountBonded() is > 0 and var before)
                {
                    GameUi.Send(Window, PickItem, 0);
                    yield return Step.Until(() => GameUi.IsOpen(Dialog), 1.5);
                    if (!GameUi.IsOpen(Dialog))
                        break;
                    yield return Step.Wait(0.2);
                    Confirm();
                    yield return Step.Until(() => Bags.CountBonded() < before, 8, "The game didn't give the materia.");
                    yield return Step.Until(() => Player.IsReady, 8);
                    yield return Step.Wait(0.3);
                }
            }
        }
        finally
        {
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private static unsafe void Confirm()
    {
        var addon = (AddonMaterializeDialog*)GameUi.Get(Dialog);
        if (addon != null)
            GameUi.Click(&addon->AtkUnitBase, addon->YesButton);
    }
}
