using System.Reflection;
using Newtonsoft.Json;
using TirelessDuty.Core;

namespace TirelessDuty;

/// <summary>Sets of settings that can be switched, each in its own file. Framework or draw thread only.</summary>
internal sealed class Profiles
{
    public const string Default = "Default";

    private static readonly JsonSerializerSettings Format = new() { Formatting = Formatting.Indented, ObjectCreationHandling = ObjectCreationHandling.Replace };

    /// <summary>What a profile consists of.</summary>
    public static readonly PropertyInfo[] Settings =
        [.. typeof(Configuration).GetProperties().Where(x => x.CanWrite && x.GetCustomAttribute<SharedAttribute>() is null)];

    private static readonly PropertyInfo VersionProperty = typeof(Configuration).GetProperty(nameof(Configuration.Version))!;

    private readonly Configuration config;
    private readonly string folder;

    public Profiles(Configuration config)
    {
        this.config = config;
        this.folder = Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "profiles");
        Directory.CreateDirectory(this.folder);
        this.Refresh();
    }

    public IReadOnlyList<string> Names { get; private set; } = [];

    /// <summary>Everything that changes belongs to the profile in use.</summary>
    public void Save()
    {
        this.config.Save();
        try
        {
            File.WriteAllText(this.FileOf(this.config.Profile), Write(this.config));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Svc.Log.Error(e, "The profile can't be saved");
        }
    }

    /// <summary>Returns why it can't be used, or null.</summary>
    public string? Use(string name)
    {
        if (name == this.config.Profile)
            return null;
        try
        {
            var read = Read(File.ReadAllText(this.FileOf(name)));
            this.Save();
            Copy(read, this.config);
            this.config.Profile = name;
            this.config.Save();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Svc.Log.Error(e, $"The profile {name} can't be read");
            return $"The profile {name} can't be read: {e.Message}";
        }
    }

    /// <summary>A copy of the one in use, which is used from now on. Returns why it can't be made, or null.</summary>
    public string? Create(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return "This name isn't possible.";
        if (this.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
            return "There is a profile with this name already.";
        this.Save();
        this.config.Profile = name;
        this.Save();
        this.Refresh();
        return null;
    }

    public void Delete(string name)
    {
        if (name == Default || name == this.config.Profile)
            return;
        File.Delete(this.FileOf(name));
        foreach (var (character, _) in this.config.ProfileOf.Where(x => x.Value == name).ToList())
            this.config.ProfileOf.Remove(character);
        this.config.Save();
        this.Refresh();
    }

    /// <summary>The settings as text, for someone else.</summary>
    public string Export() => Write(this.config);

    /// <summary>Returns why it can't be read, or null.</summary>
    public string? Import(string name, string text)
    {
        Configuration read;
        try
        {
            read = Read(text);
        }
        catch (JsonException)
        {
            return "The clipboard has no profile of Tireless Duty.";
        }

        if (this.Create(name) is { } problem)
            return problem;
        Copy(read, this.config);
        // What it says to other plugins or to the computer is up to the player.
        this.config.Commands = [];
        this.config.Timer.On = false;
        this.config.BuyGear = false;
        this.config.AtTheEnd = Chores.EndAction.Nothing;
        this.Save();
        return null;
    }

    private string FileOf(string name) => Path.Combine(this.folder, name + ".json");

    private void Refresh()
    {
        if (!File.Exists(this.FileOf(this.config.Profile)))
            this.Save();
        this.Names = [.. Directory.EnumerateFiles(this.folder, "*.json").Select(x => Path.GetFileNameWithoutExtension(x)).OrderByDescending(x => x == Default).ThenBy(x => x)];
    }

    private static string Write(Configuration config) =>
        JsonConvert.SerializeObject(Settings.Append(VersionProperty).ToDictionary(x => x.Name, x => x.GetValue(config)), Format);

    private static Configuration Read(string text)
    {
        var read = JsonConvert.DeserializeObject<Configuration>(text, Format) ?? throw new JsonException("It is empty.");
        ChoreList.Complete(read.Chores);
        // The first ones didn't say which version they are from.
        read.Upgrade(text.Contains($"\"{VersionProperty.Name}\"", StringComparison.Ordinal) ? read.Version : 1);
        return read;
    }

    private static void Copy(Configuration from, Configuration to)
    {
        foreach (var setting in Settings)
            setting.SetValue(to, setting.GetValue(from));
    }
}
