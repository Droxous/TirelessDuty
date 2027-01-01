using TirelessDuty.Core;

namespace TirelessDuty.Driving;

/// <summary>A path and the file it comes from.</summary>
internal sealed record StoredPath(string File, DutyPath Path, bool IsOwn)
{
    public string Id => System.IO.Path.GetFileName(this.File);
}

/// <summary>The paths of this plugin, and those of an AutoDuty that is or was installed too.</summary>
internal sealed class PathLibrary
{
    private readonly Configuration config;
    private readonly Learned learned;
    private volatile IReadOnlyList<StoredPath> all = [];
    private int reading;

    /// <summary>AutoDuty downloads its paths one after the other.</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(5);

    /// <summary>When the folder of AutoDuty had changed the last time it was read.</summary>
    private long folderChanged;

    public PathLibrary(Configuration config, Learned learned)
    {
        this.config = config;
        this.learned = learned;
        this.OwnFolder = System.IO.Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "paths");
        Directory.CreateDirectory(this.OwnFolder);
        this.Reload();
    }

    public string OwnFolder { get; }

    /// <summary>Where AutoDuty keeps its paths, next to the folder of this plugin.</summary>
    public string AutoDutyFolder => System.IO.Path.Combine(Svc.PluginInterface.ConfigDirectory.Parent!.FullName, "AutoDuty", "paths");

    public IReadOnlyList<StoredPath> All => this.all;

    public bool IsLoading { get; private set; }

    public int Unreadable { get; private set; }

    public void Reload()
    {
        this.IsLoading = true;
        var number = Interlocked.Increment(ref this.reading);
        Task.Run(() =>
        {
            try
            {
                var unreadable = 0;
                var read = Read(this.OwnFolder, true, ref unreadable);
                if (this.config.UseAutoDutyPaths && Directory.Exists(this.AutoDutyFolder))
                {
                    Volatile.Write(ref this.folderChanged, Directory.GetLastWriteTimeUtc(this.AutoDutyFolder).Ticks);
                    read.AddRange(Read(this.AutoDutyFolder, false, ref unreadable));
                }

                // Something may have changed in the meantime, and then another one is reading already.
                if (number != Volatile.Read(ref this.reading))
                    return;
                this.all = Sort(read);
                this.Unreadable = unreadable;
            }
            catch (Exception e)
            {
                Svc.Log.Error(e, "The paths can't be read");
            }
            finally
            {
                if (number == Volatile.Read(ref this.reading))
                    this.IsLoading = false;
            }
        });
    }

    /// <summary>Reads everything again once AutoDuty has brought new paths.</summary>
    public void LookForNew()
    {
        if (this.IsLoading || !this.config.UseAutoDutyPaths || !Directory.Exists(this.AutoDutyFolder))
            return;
        var changed = Directory.GetLastWriteTimeUtc(this.AutoDutyFolder);
        if (changed.Ticks == Volatile.Read(ref this.folderChanged) || DateTime.UtcNow - changed < Settled)
            return;
        Volatile.Write(ref this.folderChanged, changed.Ticks);
        this.Reload();
    }

    /// <summary>Why there is no way through a dungeon.</summary>
    public string Explain(string duty) => this.config.UseAutoDutyPaths && this.all.All(x => x.IsOwn)
        ? $"There is no path for {duty}. Install AutoDuty and leave it on for a few minutes, until it has loaded its paths. They stay when you switch it off or remove it."
        : $"There is no path for {duty}.";

    public bool IsEnabled(StoredPath path) => !this.config.DisabledPaths.Contains(path.Id);

    /// <summary>The path the player chose for a job, or for all of them.</summary>
    public string? ChoiceFor(uint territory, uint job) =>
        this.config.PathChoices.TryGetValue(territory, out var choices) ? choices.GetValueOrDefault(job) ?? choices.GetValueOrDefault(0u) : null;

    public void Choose(uint territory, uint job, string? path)
    {
        if (!this.config.PathChoices.TryGetValue(territory, out var choices))
            this.config.PathChoices[territory] = choices = [];
        if (path is null)
            choices.Remove(job);
        else
            choices[job] = path;
        if (choices.Count == 0)
            this.config.PathChoices.Remove(territory);
    }

    /// <summary>The best path of a duty: the chosen one, then an own one, then the plainest name, since the others are for special ways to play.</summary>
    public StoredPath? Find(uint territory, uint job = 0) => this.all
        .Where(x => x.Path.TerritoryId == territory && x.Path.IsRunnable && this.IsEnabled(x))
        .OrderByDescending(x => x.Id == this.ChoiceFor(territory, job))
        // One that ended in nowhere the last times comes after all others.
        .ThenBy(x => this.config.RepairPaths && this.learned.Memory.Paths.GetValueOrDefault(x.Id)?.IsHopeless == true)
        .ThenByDescending(x => x.IsOwn)
        .ThenBy(x => x.Path.Name.Contains('「') || x.Path.Name.Contains("W2W"))
        .ThenBy(x => x.Path.Name.Length)
        .FirstOrDefault();

    /// <summary>Whether there is another path that may still work.</summary>
    public bool HasOther(uint territory, string id) => this.all.Any(x => x.Id != id && x.Path.TerritoryId == territory && x.Path.IsRunnable && this.IsEnabled(x) &&
        this.learned.Memory.Paths.GetValueOrDefault(x.Id)?.IsHopeless != true);

    /// <summary>Returns the name of the file.</summary>
    public string Save(DutyPath path)
    {
        var name = string.Concat(path.Name.Split(System.IO.Path.GetInvalidFileNameChars()));
        var file = System.IO.Path.Combine(this.OwnFolder, $"({path.TerritoryId}) {name}.json");
        for (var i = 2; File.Exists(file); i++)
            file = System.IO.Path.Combine(this.OwnFolder, $"({path.TerritoryId}) {name} {i}.json");
        File.WriteAllText(file, PathFile.Write(path));
        this.Replace(new StoredPath(file, path, true));
        return System.IO.Path.GetFileName(file);
    }

    /// <summary>Writes a path of this plugin again.</summary>
    public void Update(StoredPath stored, DutyPath path)
    {
        if (!stored.IsOwn)
            return;
        File.WriteAllText(stored.File, PathFile.Write(path));
        this.Replace(stored with { Path = path });
    }

    /// <summary>Only for paths of this plugin.</summary>
    public void Delete(StoredPath path)
    {
        if (!path.IsOwn)
            return;
        File.Delete(path.File);
        this.config.DisabledPaths.Remove(path.Id);
        this.learned.ForgetPath(path.Id);
        foreach (var (territory, choices) in this.config.PathChoices.ToList())
        {
            foreach (var (job, _) in choices.Where(x => x.Value == path.Id).ToList())
                this.Choose(territory, job, null);
        }

        this.Reload();
    }

    /// <summary>Right away, since reading everything again takes a moment.</summary>
    private void Replace(StoredPath stored)
    {
        this.all = Sort(this.all.Where(x => x.File != stored.File).Append(stored));
        this.Reload();
    }

    private static List<StoredPath> Sort(IEnumerable<StoredPath> paths) =>
        [.. paths.OrderBy(x => x.Path.TerritoryId).ThenByDescending(x => x.IsOwn).ThenBy(x => x.Path.Name)];

    private static List<StoredPath> Read(string folder, bool isOwn, ref int unreadable)
    {
        var read = new List<StoredPath>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try
            {
                var text = File.ReadAllText(file);
                read.Add(new StoredPath(file, isOwn ? PathFile.Read(text) : AutoDutyPathReader.Read(System.IO.Path.GetFileName(file), text), isOwn));
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                unreadable++;
                Svc.Log.Warning($"{System.IO.Path.GetFileName(file)} can't be read: {e.Message}");
            }
        }

        return read;
    }
}
