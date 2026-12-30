using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TirelessDuty.Core;

/// <summary>Reads and writes the paths of this plugin.</summary>
public static class PathFile
{
    private const int Version = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowOutOfOrderMetadataProperties = true,
        Converters = { new PointConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed record Content(int Format, uint Territory, string Name, IReadOnlyList<PathStep>? Steps);

    public static string Write(DutyPath path) =>
        JsonSerializer.Serialize(new Content(Version, path.TerritoryId, path.Name, path.Steps), Options);

    /// <exception cref="FormatException">The text isn't a path, or one from a newer version.</exception>
    public static DutyPath Read(string json)
    {
        Content? content;
        try
        {
            content = JsonSerializer.Deserialize<Content>(json, Options);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new FormatException("This isn't a Tireless Duty path: " + e.Message, e);
        }

        if (content is not { Territory: > 0, Steps: not null })
            throw new FormatException("This isn't a Tireless Duty path.");
        if (content.Format > Version)
            throw new FormatException("This path needs a newer version of Tireless Duty.");

        return new DutyPath(content.Territory, content.Name ?? "", content.Steps)
        {
            Problems = content.Steps.Any(x => x.Kind == StepKind.Unsupported) ? ["It has steps that Tireless Duty can't do."] : [],
        };
    }

    /// <summary>A single step, for those who want to change everything about it.</summary>
    public static string WriteStep(PathStep step) => JsonSerializer.Serialize(step, Options);

    /// <exception cref="FormatException">The text isn't a step.</exception>
    public static PathStep ReadStep(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<PathStep>(json, Options) ?? throw new FormatException("This isn't a step.");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new FormatException("This isn't a step: " + e.Message, e);
        }
    }

    /// <summary>A point as [x, y, z].</summary>
    private sealed class PointConverter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var parts = JsonSerializer.Deserialize<float[]>(ref reader, options);
            return parts is { Length: 3 } ? new Vector3(parts[0], parts[1], parts[2]) : throw new JsonException("A point needs three numbers.");
        }

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"[{value.X:0.##}, {value.Y:0.##}, {value.Z:0.##}]");
            writer.WriteRawValue(text);
        }
    }
}
