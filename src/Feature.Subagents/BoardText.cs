using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Feature.Subagents;

/// <summary>The words and figures of the subagents window, as it shows them.</summary>
public static class BoardText
{
    private const string GptPrefix = "gpt-";

    /// <summary>
    /// A model id as a name: <c>claude-opus-5-6</c> reads "Opus 5.6",
    /// <c>claude-haiku-5-5-20261001[1m]</c> "Haiku 5.5", <c>us.anthropic.claude-sonnet-5-6</c>
    /// "Sonnet 5.6", and the older order <c>claude-3-5-sonnet-20241022</c> "Sonnet 3.5". What
    /// follows the last <c>claude-</c> is taken, a bracketed suffix dropped; the first part that
    /// is not a number is the family, the parts that are one or two digits are the version. An
    /// id without a family part reads as itself; null or empty as empty. OpenAI's order is kept:
    /// <c>gpt-6.3-astra</c> reads "GPT-6.3 Astra", <c>gpt-5.5</c> "GPT-5.5".
    /// </summary>
    public static string ModelName(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return string.Empty;
        }

        string text = id.Trim();
        int bracket = text.IndexOf('[', StringComparison.Ordinal);
        if (bracket >= 0)
        {
            text = text[..bracket];
        }

        if (text.StartsWith(GptPrefix, StringComparison.OrdinalIgnoreCase) && text.Length > GptPrefix.Length)
        {
            string[] words = text[GptPrefix.Length..].Split('-', StringSplitOptions.RemoveEmptyEntries);
            return "GPT-" + string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        }

        int at = text.LastIndexOf("claude-", StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            text = text[(at + "claude-".Length)..];
        }

        string[] parts = text.Split('-', StringSplitOptions.RemoveEmptyEntries);
        string? word = parts.FirstOrDefault(p => !p.All(char.IsAsciiDigit));
        if (word is null)
        {
            return id.Trim();
        }

        string family = char.ToUpperInvariant(word[0]) + word[1..];
        string version = string.Join('.', parts.Where(p => p.Length is 1 or 2 && p.All(char.IsAsciiDigit)));
        return version.Length == 0 ? family : family + " " + version;
    }

    /// <summary>
    /// A duration as shown: under a minute in seconds (<c>45s</c>), under an hour in minutes and
    /// seconds (<c>4m 12s</c>), else in hours and minutes (<c>1h 05m</c>). A negative one reads
    /// as <c>0s</c>.
    /// </summary>
    public static string Elapsed(long milliseconds)
    {
        long s = Math.Max(0, milliseconds) / 1000;
        if (s < 60)
        {
            return s.ToString(CultureInfo.InvariantCulture) + "s";
        }

        if (s < 3600)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{s / 60}m {s % 60:00}s");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{s / 3600}h {s % 3600 / 60:00}m");
    }

    /// <summary>
    /// A token count as shown: under a thousand as is (<c>840</c>), under a million in rounded
    /// thousands (<c>84K</c>), else in millions with one decimal (<c>1.3M</c>). Halves round
    /// away from zero; a negative count reads as 0.
    /// </summary>
    public static string Tokens(long n)
    {
        if (n < 0)
        {
            n = 0;
        }

        if (n < 1000)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }

        long thousands = (long)Math.Round(n / 1000.0, MidpointRounding.AwayFromZero);
        if (thousands < 1000)
        {
            return thousands.ToString(CultureInfo.InvariantCulture) + "K";
        }

        return Math.Round(n / 1_000_000.0, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture) + "M";
    }

    /// <summary>The engine's cost estimate as shown: <c>about $0.42</c>. It is an estimate at list prices, not a bill.</summary>
    public static string Cost(double usd) =>
        "about $" + Math.Max(0, usd).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>
    /// The line that stands for a session's finished agents: <c>3 finished</c>, and with failed
    /// ones among them <c>3 finished (1 failed)</c>, with a no-break space inside the brackets.
    /// </summary>
    public static string FinishedCount(int finished, int failed) => failed > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{finished} finished ({failed}\u00A0failed)")
        : string.Create(CultureInfo.InvariantCulture, $"{finished} finished");

    /// <summary>
    /// A moment (Unix milliseconds) as the date and time in <paramref name="zone"/>:
    /// <c>31 Dec 14:32</c>, on a 12-hour clock <c>31 Dec 2:32 PM</c>, with a no-break space
    /// before AM or PM. A moment outside the calendar reads as its first or last one. Throws
    /// <see cref="ArgumentNullException"/> for a null zone.
    /// </summary>
    public static string DateAndTime(long unixMs, TimeZoneInfo zone, bool is24Hour)
    {
        ArgumentNullException.ThrowIfNull(zone);
        long inCalendar = Math.Clamp(unixMs, DateTimeOffset.MinValue.ToUnixTimeMilliseconds(), DateTimeOffset.MaxValue.ToUnixTimeMilliseconds());
        DateTimeOffset local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(inCalendar), zone);
        return local.ToString(is24Hour ? "d MMM HH:mm" : "d MMM h:mm\u00A0tt", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether a culture's short time pattern is of a 24-hour clock: <c>HH:mm</c> is,
    /// <c>h:mm tt</c> is not. Throws <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public static bool Is24Hour(string shortTimePattern)
    {
        ArgumentNullException.ThrowIfNull(shortTimePattern);
        return shortTimePattern.Contains('H', StringComparison.Ordinal);
    }

    /// <summary>The last folder of a path (<c>C:\Projects\ytaudio</c> reads "ytaudio"); the path itself when it has none; empty for null or empty.</summary>
    public static string FolderName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string trimmed = path.Trim().TrimEnd('\\', '/');
        string name = Path.GetFileName(trimmed);
        return name.Length == 0 ? path.Trim() : name;
    }
}
