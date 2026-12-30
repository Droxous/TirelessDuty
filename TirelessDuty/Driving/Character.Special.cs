using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>What only a few duties ask for.</summary>
internal sealed partial class Character
{
    private const uint BlueMage = 36;

    /// <summary>The cannon of magitek armor.</summary>
    private const uint Cannon = 1128;
    private const float CannonRange = 25;

    private const float MarkRange = 30;

    public const string RewardWindow = "JournalResult";
    private const string VoteWindow = "VVDVoteRoute";
    private const int VoteFavorite = 3;

    private static readonly string[] Signs =
    [
        "attack1", "attack2", "attack3", "attack4", "attack5", "attack6", "attack7", "attack8", "bind1", "bind2", "bind3", "ignore1", "ignore2",
        "circle", "cross", "square", "triangle", "off",
    ];

    private readonly HashSet<ulong> marked = [];
    private bool shoots;
    private DateTime nextShot;

    public unsafe bool AnswerReward(bool accept)
    {
        var addon = (AddonJournalResult*)GameUi.Get(RewardWindow);
        return addon != null && GameUi.Click(&addon->AtkUnitBase, accept ? addon->CompleteButton : addon->DeclineButton);
    }

    public WalkState WalkStraight(Vector3 point) => navigation.WalkStraight(point);

    public unsafe void UseAction(string type, uint id)
    {
        if (Enum.TryParse<ActionType>(type, true, out var kind))
            ActionManager.Instance()->UseAction(kind, id, Svc.Targets.Target?.GameObjectId ?? Svc.Objects.LocalPlayer?.GameObjectId ?? 0);
    }

    public unsafe void Face(Vector3 point)
    {
        ActionManager.Instance()->AutoFaceTargetPosition(&point);
        var way = point - Player.Position;
        Look(MathF.Atan2(way.X, way.Z));
        this.facedAt = DateTime.UtcNow;
    }

    /// <summary>Turns the camera. Walking forward goes where it looks.</summary>
    private static unsafe void Look(float rotation)
    {
        var camera = CameraManager.Instance()->GetActiveCamera();
        if (camera != null)
            camera->DirH = MathF.IEEERemainder(rotation + MathF.PI, MathF.Tau);
    }

    public bool Vote(int option)
    {
        if (!GameUi.IsOpen(VoteWindow))
            return false;
        // The first answer is the way of the companion who was picked last.
        if (option == 0)
            world.Route = GameUi.Number(VoteWindow, VoteFavorite) switch { 2 => 10, 3 => 6, _ => 1 };
        GameUi.Send(VoteWindow, 1, option);
        return true;
    }

    public void SetBlueSpell(int number, bool on)
    {
        if (BlueMagic.Spells.FirstOrDefault(x => x.Number == number) is not { } spell || Player.JobId != BlueMage)
            return;
        var loadout = BlueMagic.Loadout();
        var at = Array.IndexOf(loadout, spell.Id);
        if (on == at >= 0)
            return;
        var place = on ? Array.IndexOf(loadout, 0u) : at;
        if (place < 0)
            return;
        loadout[place] = on ? spell.Id : 0;
        BlueMagic.Set(loadout);
    }

    public void SetBossModule(string name, bool on) => bossMod.SetModule(name, on);

    public void MarkNext(string sign)
    {
        // Not a sign, but it belongs to it: the marked ones have to be fought one by one.
        if (sign == "single")
        {
            Svc.Commands.ProcessCommand("/rotation Settings AoEType Off");
            return;
        }

        if (!Signs.Contains(sign))
            return;
        if (World.Enemies(MarkRange).FirstOrDefault(x => !this.marked.Contains(x.GameObjectId)) is not { } enemy)
            return;
        this.marked.Add(enemy.GameObjectId);
        Svc.Targets.Target = enemy;
        GameChat.Send($"/mk {sign} <t>");
    }

    public void Shoot(bool on) => this.shoots = on;

    /// <summary>To be told all the time. Only does something in a machine with a cannon.</summary>
    public unsafe void KeepShooting()
    {
        if (!this.shoots || !Player.IsMounted || DateTime.UtcNow < this.nextShot)
            return;
        this.nextShot = DateTime.UtcNow.AddSeconds(0.1);
        if (World.Enemies(CannonRange).FirstOrDefault() is not { } enemy || Svc.Objects.LocalPlayer is not { } own)
            return;
        Svc.Targets.Target = enemy;
        var at = enemy.Position;
        ActionManager.Instance()->AutoFaceTargetPosition(&at);
        ActionManager.Instance()->UseActionLocation(ActionType.Action, Cannon, own.GameObjectId, &at);
    }
}
