using System.Globalization;
using System.Text.Json;

namespace VrT3Code.Protocol.Orchestration;

public static class T3JsonParsers
{
    private static readonly string[] ProjectAccentPalette =
    {
        "#8b5cf6",
        "#38bdf8",
        "#f97316",
        "#34d399",
        "#ec4899",
        "#eab308",
    };

    public static string? ReadString(JsonElement obj, params string[] propertyNames)
    {
        if (obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (string name in propertyNames)
        {
            if (obj.TryGetProperty(name, out JsonElement prop))
            {
                if (prop.ValueKind == JsonValueKind.String)
                {
                    string? val = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        return val;
                    }
                }
                else if (prop.ValueKind == JsonValueKind.Number)
                {
                    return prop.ToString();
                }
            }
        }

        return null;
    }

    public static bool? ReadBool(JsonElement obj, params string[] propertyNames)
    {
        if (obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (string name in propertyNames)
        {
            if (obj.TryGetProperty(name, out JsonElement prop))
            {
                if (prop.ValueKind == JsonValueKind.True)
                {
                    return true;
                }

                if (prop.ValueKind == JsonValueKind.False)
                {
                    return false;
                }
            }
        }

        return null;
    }

    public static double? ReadDouble(JsonElement obj, params string[] propertyNames)
    {
        if (obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (string name in propertyNames)
        {
            if (obj.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Number)
            {
                if (prop.TryGetDouble(out double value))
                {
                    return value;
                }
            }
        }

        return null;
    }

    public static DateTimeOffset? ReadTimestamp(JsonElement obj, params string[] propertyNames)
    {
        if (obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (string name in propertyNames)
        {
            if (!obj.TryGetProperty(name, out JsonElement prop))
            {
                continue;
            }

            if (prop.ValueKind == JsonValueKind.String)
            {
                string? raw = prop.GetString();
                if (!string.IsNullOrWhiteSpace(raw) &&
                    DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed))
                {
                    return parsed;
                }
            }
            else if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out long unixVal))
            {
                return unixVal > 10_000_000_000L
                    ? DateTimeOffset.FromUnixTimeMilliseconds(unixVal)
                    : DateTimeOffset.FromUnixTimeSeconds(unixVal);
            }
        }

        return null;
    }

    public static bool TryGetArray(JsonElement obj, out JsonElement arrayElement, params string[] propertyNames)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (string name in propertyNames)
            {
                if (obj.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Array)
                {
                    arrayElement = prop;
                    return true;
                }
            }
        }

        arrayElement = default;
        return false;
    }

    public static bool TryGetObject(JsonElement obj, out JsonElement childObject, params string[] propertyNames)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (string name in propertyNames)
            {
                if (obj.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Object)
                {
                    childObject = prop;
                    return true;
                }
            }
        }

        childObject = default;
        return false;
    }

    public static string MakeMonogram(string? projectName)
    {
        if (string.IsNullOrWhiteSpace(projectName))
        {
            return "T3";
        }

        string trimmed = projectName.Trim();
        string[] tokens = trimmed.Split(new[] { '-', '_', ' ', '/', '.' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length >= 2)
        {
            return $"{char.ToUpperInvariant(tokens[0][0])}{char.ToUpperInvariant(tokens[1][0])}";
        }

        return trimmed.Length >= 2
            ? trimmed[..2].ToUpperInvariant()
            : trimmed.ToUpperInvariant();
    }

    public static string PickProjectAccentHex(string seed)
    {
        if (string.IsNullOrEmpty(seed))
        {
            return ProjectAccentPalette[0];
        }

        uint hash = 2166136261u;
        foreach (char c in seed)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return ProjectAccentPalette[hash % (uint)ProjectAccentPalette.Length];
    }
}
