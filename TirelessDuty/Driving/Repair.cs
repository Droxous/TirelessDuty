using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>Repairs what is worn with Dark Matter.</summary>
internal sealed class Repair(int below)
{
    private const string Window = "Repair";
    private const int RepairAll = 0;

    private readonly DateTime until = DateTime.UtcNow.AddSeconds(30);
    private DateTime next;

    public static bool IsNeeded(int below) => Player.WorstGear() < below;

    /// <summary>Returns true when it is done, or given up.</summary>
    public bool Update()
    {
        if (DateTime.UtcNow < this.next)
            return false;
        this.next = DateTime.UtcNow.AddSeconds(1);

        if (!IsNeeded(below) || DateTime.UtcNow > this.until)
        {
            GameUi.Close(Window);
            return true;
        }

        if (GameUi.IsOpen(Window))
        {
            if (!GameUi.Answer(true))
                GameUi.Send(Window, RepairAll);
        }
        else if (Player.IsReady)
        {
            Player.OpenRepair();
        }

        return false;
    }
}
