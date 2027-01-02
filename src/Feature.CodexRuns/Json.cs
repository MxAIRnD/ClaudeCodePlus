using System;
using System.Globalization;
using System.Text.Json;

namespace Feature.CodexRuns;

/// <summary>Reads single fields of the foreign JSON objects.</summary>
internal static class Json
{
    /// <summary>The string of that name; null when it is absent, empty, no string or no valid text.</summary>
    internal static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement value) ? Text(value) : null;

    /// <summary>The element's string; null when it is empty, no string or no valid text.</summary>
    internal static string? Text(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            string? text = value.GetString();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (InvalidOperationException)
        {
            // Half a surrogate pair, as a cut through an emoji leaves.
            return null;
        }
    }

    /// <summary>The ISO 8601 time of that name in Unix milliseconds; null when it is absent or no such time.</summary>
    internal static long? TimeMs(JsonElement parent, string name) => TimeMs(Text(parent, name));

    /// <summary>An ISO 8601 time in Unix milliseconds, UTC when it names no zone; null for anything else.</summary>
    internal static long? TimeMs(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
            ? time.ToUnixTimeMilliseconds()
            : null;
}
