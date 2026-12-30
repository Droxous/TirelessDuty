using System.Globalization;
using System.Reflection;

namespace TirelessDuty.Core;

/// <summary>Reads and changes simple settings by their names, for commands and macros.</summary>
public static class SettingText
{
    /// <param name="settings">What there is to be changed.</param>
    /// <returns>Each name with the value it has now.</returns>
    public static List<string> List(IEnumerable<PropertyInfo> settings, object owner) =>
        [.. settings.Where(IsSimple).Select(x => $"{x.Name} = {Convert.ToString(x.GetValue(owner), CultureInfo.InvariantCulture)}").Order()];

    /// <summary>Without a value a switch is turned over. Returns what the setting is now.</summary>
    /// <exception cref="FormatException">There is no such setting, or it can't have this value.</exception>
    public static string Set(IEnumerable<PropertyInfo> settings, object owner, string name, string value)
    {
        var setting = settings.FirstOrDefault(x => IsSimple(x) && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                      throw new FormatException($"There is no setting called \"{name}\".");
        setting.SetValue(owner, Read(setting, value.Trim(), setting.GetValue(owner)!));
        return $"{setting.Name} = {Convert.ToString(setting.GetValue(owner), CultureInfo.InvariantCulture)}";
    }

    private static object Read(PropertyInfo setting, string value, object now)
    {
        var type = setting.PropertyType;
        if (type == typeof(bool))
        {
            return value.ToLowerInvariant() switch
            {
                "" => !(bool)now,
                "on" or "true" or "yes" or "1" => true,
                "off" or "false" or "no" or "0" => false,
                _ => throw new FormatException($"{setting.Name} can be on or off."),
            };
        }

        if (type.IsEnum)
        {
            return Enum.TryParse(type, value, true, out var found) && Enum.IsDefined(type, found) && !int.TryParse(value, out _)
                ? found
                : throw new FormatException($"{setting.Name} can be {string.Join(", ", Enum.GetNames(type))}.");
        }

        if (type == typeof(int) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return number;
        if (type == typeof(float) && float.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var length))
            return length;
        throw new FormatException($"{setting.Name} is a number.");
    }

    private static bool IsSimple(PropertyInfo setting) =>
        setting.CanWrite && (setting.PropertyType == typeof(bool) || setting.PropertyType == typeof(int) || setting.PropertyType == typeof(float) || setting.PropertyType.IsEnum);
}
