using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TirelessDuty.Core;

/// <summary>
/// Reads the path files of an AutoDuty the user has installed. They stay where they are and aren't part of this plugin.
/// A step that can't be translated faithfully becomes a problem of the path instead of a guess.
/// </summary>
public static partial class AutoDutyPathReader
{
    private const string Wildcard = "";

    [GeneratedRegex(@"^\((?<id>\d+)\)\s*(?<name>.*)$")]
    private static partial Regex FileName();

    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex Number();

    /// <summary>The territory and the name in "(1036) Sastasha.json". Null for any other file.</summary>
    public static (uint Territory, string Name)? ParseFileName(string fileName)
    {
        var match = FileName().Match(System.IO.Path.GetFileNameWithoutExtension(fileName));
        return match.Success && uint.TryParse(match.Groups["id"].Value, out var id) ? (id, match.Groups["name"].Value.Trim()) : null;
    }

    /// <exception cref="FormatException">The file isn't an AutoDuty path.</exception>
    public static DutyPath Read(string fileName, string json)
    {
        if (ParseFileName(fileName) is not { } file)
            throw new FormatException("The file name doesn't start with a territory.");

        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('\uFEFF'), new JsonDocumentOptions { AllowTrailingCommas = true });
            if (Get(document.RootElement, "Actions") is not { ValueKind: JsonValueKind.Array } actions)
                throw new FormatException("The file has no actions.");

            var problems = new List<string>();
            // Every action stays one step, because jumps count them.
            PathStep[] steps = [.. actions.EnumerateArray().Select(x => ReadStep(file.Territory, x, problems))];
            return new DutyPath(file.Territory, file.Name, steps) { Problems = [.. problems.Distinct()] };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new FormatException("The file can't be read: " + e.Message, e);
        }
    }

    private static PathStep ReadStep(uint territory, JsonElement action, List<string> problems)
    {
        var name = Text(action, "Name");
        var note = Text(action, "Note");
        if (name.StartsWith("<--", StringComparison.Ordinal))
            return new PathStep(StepKind.Note) { Note = note.Length > 0 ? note : name };

        var scope = StepScope.Always;
        if (Get(action, "Tag") is { } tag)
        {
            var (isNote, read) = ReadTag(tag, problems);
            if (isNote)
                return new PathStep(StepKind.Note) { Note = note };
            scope = read;
        }

        string[] args = [.. (Get(action, "Arguments") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : default)
            .Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.ToString())];
        var step = Translate(territory, name, args, problems) with
        {
            At = ReadPoint(Get(action, "Position")),
            Scope = scope,
            Note = note,
            While = ReadConditions(action, "ConditionsWhile", problems),
        };

        // The action itself can come with conditions too.
        return step with
        {
            When = Join(step.When, ReadConditions(action, "Conditions", problems)),
            Until = Join(step.Until, ReadConditions(action, "ConditionsUntil", problems)),
        };
    }

    private static Condition? Join(params IEnumerable<Condition?> parts) => Condition.All([.. parts.OfType<Condition>()]);

    private static PathStep Translate(uint territory, string name, string[] args, List<string> problems)
    {
        var first = args.Length > 0 ? args[0].Trim() : Wildcard;
        PathStep Step(StepKind kind, params string[] own) => new(kind) { Args = own };
        PathStep Unsupported(string? what = null)
        {
            problems.Add(what ?? $"The step \"{name}\" isn't supported.");
            return Step(StepKind.Unsupported, [name, .. args]);
        }

        switch (name.ToLowerInvariant())
        {
            case "moveto":
                return first.Equals("false", StringComparison.OrdinalIgnoreCase) ? Step(StepKind.Move, PathStep.Straight) : Step(StepKind.Move);
            case "wait":
                return int.TryParse(first, out _) ? Step(StepKind.Wait, first) : Unsupported();
            case "stopforcombat":
                // Anything but "true" means no there, even nothing at all.
                return Step(StepKind.StopForCombat, first.Equals("true", StringComparison.OrdinalIgnoreCase) ? "on" : "off");
            case "treasurecoffer":
                return Step(StepKind.Treasure);
            case "boss":
                // Where its coffer stands.
                return PathStep.ParsePoint(first.Trim('<', '>')) is null ? Step(StepKind.Boss) : Step(StepKind.Boss, first.Trim('<', '>'));
            case "revival":
                return Step(StepKind.Checkpoint);
            case "interactable":
                string[] ids = [.. args.Select(x => x.Trim()).Where(x => x.Length > 0)];
                return ids.Length > 0 && ids.All(x => uint.TryParse(x, out _)) ? Step(StepKind.Interact, ids) : Unsupported();
            case "killinrange":
                return ParseNumber(first) is > 0 ? Step(StepKind.KillInRange, first) : Unsupported();
            case "rotation":
                return Step(StepKind.Rotation, IsOn(first) ? "on" : "off");
            case "bossmod":
                return Step(StepKind.Dodging, IsOn(first) ? "on" : "off");
            case "modifyindex":
                return int.TryParse(first, out _) ? Step(StepKind.GoToStep, first) : Unsupported();
            // The only setting of AutoDuty itself that paths change: whether it may switch the rotation on.
            case "chatcommand" when first.StartsWith("/autoduty config AutoManageRotationPluginState ", StringComparison.OrdinalIgnoreCase):
                return Step(StepKind.Rotation, first.EndsWith("true", StringComparison.OrdinalIgnoreCase) ? "on" : "off");
            case "chatcommand":
                return PathCommands.IsAllowed(first) ? Step(StepKind.Command, first) : Unsupported($"It sends \"{first}\", which Tireless Duty doesn't do.");
            case "selectyesno":
                return Step(StepKind.AnswerYesNo, first.Equals("no", StringComparison.OrdinalIgnoreCase) ? "off" : "on");
            case "selectstring":
                return int.TryParse(first, out _) ? Step(StepKind.PickOption, first) : Unsupported();
            case "jump":
                return Step(StepKind.Jump, int.TryParse(first, out _) ? first : "0");
            case "automovefor":
                return int.TryParse(first, out _) ? Step(StepKind.WalkForward, first) : Unsupported();
            case "forceattack":
                return Step(StepKind.Attack, int.TryParse(first, out _) ? first : "10000");
            case "target":
                return uint.TryParse(first, out _) ? Step(StepKind.Target, first) : Unsupported();
            // Another plugin that this one doesn't depend on.
            case "pausepandora":
                return Step(StepKind.Note);
            case "waitfor":
                // Without a word for what to wait for, AutoDuty goes on right away.
                if (first.Length > 0 && (char.IsAsciiDigit(first[0]) || first[0] == '-'))
                    return Step(StepKind.Note);
                return ReadWait(first) is { } wait ? new PathStep(StepKind.WaitFor) { Until = wait } : Unsupported($"It waits for \"{first}\", which isn't supported.");
            case "selectjournalresult":
                return Step(StepKind.AnswerReward, IsOn(first) ? "on" : "off");
            case "jumpto":
                return PathStep.ParsePoint(first) is null ? Unsupported() : Step(StepKind.JumpTo, first, args.Length > 1 && int.TryParse(args[1], out _) ? args[1].Trim() : "100");
            case "camerafacing":
                return PathStep.ParsePoint(first) is null ? Unsupported() : Step(StepKind.Face, first);
            case "action":
                return args.Length > 1 && first.Length > 0 && uint.TryParse(args[1], out _) ? Step(StepKind.UseAction, first, args[1].Trim()) : Unsupported();
            case "variantvote":
                return int.TryParse(first, out _) ? Step(StepKind.Vote, first) : Unsupported();
            case "bluload":
                return args.Length > 1 && byte.TryParse(args[1], out _) ? Step(StepKind.BlueSpell, IsOn(first) ? "on" : "off", args[1].Trim()) : Unsupported();
            case "disablebmmodule":
                return args.Length > 1 && first.Length > 0 ? Step(StepKind.BossModule, IsOn(args[1].Trim()) ? "off" : "on", first) : Unsupported();
            case "dutyspecificcode":
                return ReadSpecial(territory, first, args.Length > 1 ? args[1].Trim() : "") ?? Unsupported();
            case "conditionaction":
                return ReadConditionAction(territory, args, problems) ?? Unsupported($"The condition \"{string.Join(" & ", args)}\" isn't supported.");
            default:
                return Unsupported();
        }
    }

    /// <summary>What AutoDuty does in a single duty, under a number.</summary>
    private static PathStep? ReadSpecial(uint territory, string number, string argument)
    {
        static PathStep Step(StepKind kind, params string[] own) => new(kind) { Args = own };
        return (territory, number) switch
        {
            // Sastasha: the coral that the blood shows the color of opens the door.
            (1036, "1") => Step(StepKind.Remember, "2000212:2000213", "2001548:2000214", "2001549:2000215"),
            (1036, "2") => Step(StepKind.Interact, PathRunner.Remembered),
            (1036, "3") => Step(StepKind.Interact, "2000216"),
            // The Praetorium: the way in magitek armor.
            (1044, "1") => Step(StepKind.Shoot, "on", "2012819"),
            (1044, "2") => Step(StepKind.Shoot, "off"),
            // Xelphatol: the two winds.
            (1113, "1") => Step(StepKind.Interact, "2007400"),
            (1113, "2") => Step(StepKind.Interact, "2007401"),
            // Mount Rokkon: the guide who asks where to go, and the enemies that have to be fought alone.
            (1137, "5") => Step(StepKind.Interact, "16140") with { Answer = "0" },
            (1137, "6") => Step(StepKind.Interact, "16140") with { Answer = "1" },
            (1137, "12") => Step(StepKind.Mark, "single", "ignore1", "ignore2", "attack1"),
            (1137, "13") => Step(StepKind.Mark, "attack1"),
            // The Merchant's Tale: some are healed, and some are only outlasted.
            (1315, "1") => Step(StepKind.Tend, "19149", int.TryParse(argument, out _) ? argument : "1"),
            (1315, "2") when uint.TryParse(argument, out _) => Step(StepKind.Outlast, argument),
            _ => null,
        };
    }

    /// <summary>Steps such as "ObjectData;1016994;IsTargetable;false&amp;ModifyIndex;-1".</summary>
    private static PathStep? ReadConditionAction(uint territory, string[] args, List<string> problems)
    {
        var parts = args.Length == 1 ? args[0].Split('&') : args;
        if (parts.Length < 2)
            return null;

        var condition = ReadOldCondition(parts[0].Split(';', StringSplitOptions.TrimEntries));
        var action = parts[1].Split(';', StringSplitOptions.TrimEntries);
        // One inside another would hide its own condition.
        if (condition is null || action[0].Equals("ConditionAction", StringComparison.OrdinalIgnoreCase))
            return null;
        var step = Translate(territory, action[0], action[1..], problems);
        // The until of a wait would replace the one of the step.
        return step.Kind == StepKind.WaitFor ? null : step with { When = condition };
    }

    private static Condition? ReadOldCondition(string[] parts)
    {
        uint id = 0;
        if (parts.Length > 1)
            uint.TryParse(parts[1], out id);

        switch (parts[0].ToLowerInvariant())
        {
            case "objectdata" when parts.Length >= 4 && id > 0:
                return ReadProperty(id, parts[2], parts[3]);
            case "objectspawned" when id > 0:
                return parts.Length > 2 && bool.TryParse(parts[2], out var isThere) && !isThere ? new NotCondition(new SpawnedCondition(id)) : new SpawnedCondition(id);
            case "itemcount" when parts.Length >= 4 && id > 0 && Comparisons.Parse(parts[2]) is { } comparison && int.TryParse(parts[3], out var count):
                return new ItemCondition(id, comparison, count);
            case "getdistancetoplayer" when parts.Length >= 4 && ParsePoint(parts[1]) is { } point &&
                                            Comparisons.Parse(parts[2]) is { } comparison && ParseNumber(parts[3]) is { } distance:
                return new DistanceCondition(new Place(point), new Place(), comparison, distance);
            case "objectdistancetopoint" when parts.Length >= 5 && id > 0 && ParsePoint(parts[2]) is { } point &&
                                              Comparisons.Parse(parts[3]) is { } comparison && ParseNumber(parts[4]) is { } distance:
                return new DistanceCondition(new Place(BaseId: id), new Place(point), comparison, distance);
            default:
                return null;
        }
    }

    private static Condition? ReadWait(string text)
    {
        var parts = text.Split(';', StringSplitOptions.TrimEntries);
        switch (parts[0].ToLowerInvariant())
        {
            case "combat":
                return new CombatCondition();
            case "ooc":
                return new NotCondition(new CombatCondition());
            // The last ones are spelled like this in the files.
            case "isready" or "ready" or "isvalid":
                return new ReadyCondition();
            case "isoccupied" or "isocupied":
                return new NotCondition(new ReadyCondition());
            case "conditionflag" when parts.Length >= 3 && bool.TryParse(parts[2], out var wanted):
                return wanted ? new FlagCondition(parts[1]) : new NotCondition(new FlagCondition(parts[1]));
            case "bnpcinradius" when parts.Length >= 2 && ParseNumber(parts[1]) is { } radius:
                return new EnemiesCondition(radius);
            case "addon" when parts.Length >= 2:
                return new WindowCondition(parts[1]);
            default:
                return null;
        }
    }

    private static Condition? ReadConditions(JsonElement action, string property, List<string> problems)
    {
        if (Get(action, property) is not { ValueKind: JsonValueKind.Array } list)
            return null;

        var read = new List<Condition>();
        foreach (var item in list.EnumerateArray())
        {
            if (ReadCondition(item) is { } condition)
                read.Add(condition);
            else
                problems.Add($"The condition \"{ConditionName(item)}\" isn't supported.");
        }

        return Condition.All(read);
    }

    private static Condition? ReadCondition(JsonElement item)
    {
        switch (ConditionName(item))
        {
            case "ObjectData":
                return ReadProperty(Whole(item, "baseId"), Text(item, "property"), Text(item, "value"));
            case "ItemCount" when Comparisons.Parse(Text(item, "operatorValue")) is { } comparison:
                return new ItemCondition(Whole(item, "itemId"), comparison, (int)Whole(item, "quantity"));
            case "Distance" when Comparisons.Parse(Text(item, "operatorValue")) is { } comparison &&
                                 ReadPlace(item, "origin") is { } from && ReadPlace(item, "target") is { } to:
                return new DistanceCondition(from, to, comparison, ParseNumber(Text(item, "distance")) ?? 0);
            case "Job" when JobGroups.IsKnown(Text(item, "job")):
                return new JobCondition(Text(item, "job"));
            case "ConditionFlag" when Text(item, "flag") is { Length: > 0 } flag && !char.IsAsciiDigit(flag[0]):
                return new FlagCondition(flag);
            case "VariantPath" when Get(item, "pathIndices") is { ValueKind: JsonValueKind.Array } routes:
                return new RouteCondition([.. routes.EnumerateArray().Select(x => x.GetInt32())]);
            case "Collision" when ulong.TryParse(Text(item, "id"), out var wall):
                return new BlockedCondition(Text(item, "type") is { Length: > 0 } kind ? kind : "CollisionBox", wall);
            case "ToDo" when Comparisons.Parse(Text(item, "operatorValue")) is { } comparison && int.TryParse(Text(item, "count"), out var goal):
                return new ObjectiveCondition((int)Whole(item, "index"), comparison, goal);
            case "ActionStatus" when Whole(item, "id") is > 0 and var action:
                return new ActionCondition(Text(item, "type"), action, Whole(item, "statusCode"));
            case "Not" when Get(item, "condition") is { ValueKind: JsonValueKind.Object } inner:
                return ReadCondition(inner) is { } negated ? new NotCondition(negated) : null;
            case "And" or "Or" when Get(item, "conditions") is { ValueKind: JsonValueKind.Array } list:
                Condition?[] parts = [.. list.EnumerateArray().Select(ReadCondition)];
                if (parts.Length == 0 || parts.Contains(null))
                    return null;
                return ConditionName(item) == "And" ? new AllCondition(parts!) : new AnyCondition(parts!);
            default:
                return null;
        }
    }

    private static ObjectCondition? ReadProperty(uint id, string property, string value)
    {
        if (id == 0 || !Enum.TryParse<ObjectProperty>(property is "NamePlateIconId" ? nameof(ObjectProperty.MarkerIcon) : property, true, out var known))
            return null;
        if (bool.TryParse(value, out var on))
            return new ObjectCondition(id, known, on ? 1u : 0);
        return uint.TryParse(value, out var number) ? new ObjectCondition(id, known, number) : null;
    }

    private static Place? ReadPlace(JsonElement item, string end) => Text(item, end) switch
    {
        "Player" or "0" => new Place(),
        "Object" or "1" when Whole(item, end + "Id") is > 0 and var id => new Place(BaseId: id),
        "Location" or "2" => new Place(ReadPoint(Get(item, end + "Loc")) ?? Vector3.Zero),
        _ => null,
    };

    /// <summary>"AutoDuty.Data.PathActionConditionDistance, AutoDuty" is a Distance.</summary>
    private static string ConditionName(JsonElement item)
    {
        const string prefix = "PathActionCondition";
        var type = Text(item, "$type").Split(',')[0];
        var at = type.LastIndexOf(prefix, StringComparison.Ordinal);
        return at < 0 ? type : type[(at + prefix.Length)..];
    }

    private static (bool IsNote, StepScope Scope) ReadTag(JsonElement tag, List<string> problems)
    {
        if (tag.ValueKind == JsonValueKind.Number)
        {
            var bits = tag.GetInt32();
            return ((bits & 4) != 0, (StepScope)(bits & 3) | ((bits & 16) != 0 ? StepScope.Loot : 0) | ((bits & 32) != 0 ? StepScope.WallToWall : 0));
        }

        var scope = StepScope.Always;
        foreach (var part in (tag.GetString() ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "comment":
                    return (true, scope);
                case "synced":
                    scope |= StepScope.Synced;
                    break;
                case "unsynced":
                    scope |= StepScope.Unsynced;
                    break;
                case "treasure":
                    scope |= StepScope.Loot;
                    break;
                case "w2w":
                    scope |= StepScope.WallToWall;
                    break;
                case "none" or "revival":
                    break;
                default:
                    problems.Add($"The tag \"{part}\" isn't supported.");
                    break;
            }
        }

        return (false, scope);
    }

    private static bool IsOn(string text) => text.Equals("on", StringComparison.OrdinalIgnoreCase) || text.Equals("true", StringComparison.OrdinalIgnoreCase);

    private static float? ParseNumber(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static Vector3? ParsePoint(string text)
    {
        var parts = Number().Matches(text);
        return parts.Count == 3 ? new Vector3(ParseNumber(parts[0].Value)!.Value, ParseNumber(parts[1].Value)!.Value, ParseNumber(parts[2].Value)!.Value) : null;
    }

    /// <summary>The origin means that there is no place to walk to.</summary>
    private static Vector3? ReadPoint(JsonElement? value)
    {
        if (value is not { ValueKind: JsonValueKind.Object } point)
            return null;
        float Part(string name) => ParseNumber(Text(point, name)) ?? 0;
        var read = new Vector3(Part("X"), Part("Y"), Part("Z"));
        return read == Vector3.Zero ? null : read;
    }

    private static JsonElement? Get(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return property.Value;
        }

        return null;
    }

    private static string Text(JsonElement element, string name) => Get(element, name) switch
    {
        null or { ValueKind: JsonValueKind.Null } => "",
        { ValueKind: JsonValueKind.String } text => text.GetString() ?? "",
        { } other => other.ToString(),
    };

    private static uint Whole(JsonElement element, string name) => uint.TryParse(Text(element, name), out var number) ? number : 0;
}
