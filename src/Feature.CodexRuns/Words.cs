using System;
using System.IO;
using System.Linq;

namespace Feature.CodexRuns;

/// <summary>Codex's texts as a line of a list.</summary>
internal static class Words
{
    // More than a row ever shows, and no more: an answer may be one line of a hundred thousand characters.
    private const int MaxLength = 300;

    private const int StampLength = 14; // 270102_093000_

    /// <summary>
    /// The first line with something in it, trimmed, without a heading's <c>#</c> marks and cut to
    /// 300 characters: the subagents-feed mod's rule for an answer. Empty when there is none.
    /// </summary>
    internal static string FirstLine(string? text)
    {
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> words = line.Trim();
            if (words.IsEmpty)
            {
                continue;
            }

            int marks = words.IndexOfAnyExcept('#');
            if (marks is >= 1 and <= 6 && char.IsWhiteSpace(words[marks]))
            {
                words = words[marks..].TrimStart();
            }

            // A cut through an emoji would leave half of it.
            return words[..Math.Min(words.Length, words.Length > MaxLength && char.IsHighSurrogate(words[MaxLength - 1]) ? MaxLength - 1 : MaxLength)].ToString();
        }

        return string.Empty;
    }

    /// <summary>
    /// A prompt file's name as a title: <c>270102_093000_check-the-build.md</c> reads "Check the
    /// build". The time stamp in front is dropped, dashes and underscores read as spaces. Null
    /// when nothing is left.
    /// </summary>
    internal static string? TitleOf(string? promptFile)
    {
        string name = Path.GetFileNameWithoutExtension(promptFile) ?? string.Empty;
        if (name.Length >= StampLength && name.Take(StampLength).Select((c, i) => i is 6 or 13 ? c == '_' : char.IsAsciiDigit(c)).All(isRight => isRight))
        {
            name = name[StampLength..];
        }

        name = name.Replace('-', ' ').Replace('_', ' ').Trim();
        return name.Length == 0 ? null : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
