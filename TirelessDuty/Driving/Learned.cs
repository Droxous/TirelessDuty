using TirelessDuty.Core;

namespace TirelessDuty.Driving;

/// <summary>What was learned so far, and its file.</summary>
internal sealed class Learned
{
    private readonly string file = Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "learned.json");

    public Learned() => this.Memory = Memory.Read(this.file);

    public Memory Memory { get; private set; }

    public void Save()
    {
        try
        {
            this.Memory.Write(this.file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "What was learned can't be saved");
        }
    }

    public void ForgetPath(string id)
    {
        this.Memory.Paths.Remove(id);
        this.Save();
    }

    public void ForgetEnemies()
    {
        this.Memory.Enemies.Clear();
        this.Save();
    }
}
