using System.Globalization;
using System.Text.RegularExpressions;
using Island.Core.Models;

namespace Island.Core.Services;

/// <summary>
/// Parses standard LRC synchronized lyric sheets and locates the active lyric line for a playback position.
/// </summary>
public static partial class LrcLyricsParser
{
    private static readonly TimeSpan VocalLeadOffset = TimeSpan.FromMilliseconds(220);

    [GeneratedRegex(@"\[(?<min>\d{1,3}):(?<sec>\d{1,2})(?:[.:](?<frac>\d{1,3}))?\]", RegexOptions.Compiled)]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"^\[offset:(?<ms>[+-]?\d+)\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex OffsetHeaderRegex();

    /// <summary>
    /// Parses an LRC-formatted string into chronologically ordered lyric lines.
    /// </summary>
    public static IReadOnlyList<LyricLine> Parse(string? lrcContent)
    {
        if (string.IsNullOrWhiteSpace(lrcContent))
        {
            return [];
        }

        var lines = lrcContent.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        var entries = new List<LyricLine>(lines.Length);
        var offsetMs = 0;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var offsetMatch = OffsetHeaderRegex().Match(trimmed);
            if (offsetMatch.Success && int.TryParse(offsetMatch.Groups["ms"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOffset))
            {
                offsetMs = parsedOffset;
                continue;
            }

            var matches = TimestampRegex().Matches(trimmed);
            if (matches.Count == 0)
            {
                continue;
            }

            var lastMatch = matches[^1];
            var textStart = lastMatch.Index + lastMatch.Length;
            var lyricText = textStart < trimmed.Length ? trimmed[textStart..].Trim() : string.Empty;

            foreach (Match m in matches)
            {
                if (!int.TryParse(m.Groups["min"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
                    !int.TryParse(m.Groups["sec"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                {
                    continue;
                }

                var ms = 0;
                if (m.Groups["frac"].Success)
                {
                    var fracStr = m.Groups["frac"].Value;
                    if (int.TryParse(fracStr, NumberStyles.None, CultureInfo.InvariantCulture, out var fracVal))
                    {
                        ms = fracStr.Length switch
                        {
                            1 => fracVal * 100,
                            2 => fracVal * 10,
                            _ => fracVal
                        };
                    }
                }

                var stamp = TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds) + TimeSpan.FromMilliseconds(ms);
                entries.Add(new LyricLine(stamp, lyricText));
            }
        }

        if (entries.Count == 0)
        {
            return [];
        }

        if (offsetMs != 0)
        {
            var delta = TimeSpan.FromMilliseconds(offsetMs);
            for (var i = 0; i < entries.Count; i++)
            {
                var shifted = entries[i].Timestamp - delta;
                entries[i] = entries[i] with { Timestamp = shifted < TimeSpan.Zero ? TimeSpan.Zero : shifted };
            }
        }

        entries.Sort(static (a, b) => a.Timestamp.CompareTo(b.Timestamp));

        // Merge duplicate consecutive empty markers cleanly while keeping single instrumental pause breaks.
        var cleaned = new List<LyricLine>(entries.Count);
        foreach (var item in entries)
        {
            if (string.IsNullOrEmpty(item.Text) && cleaned.Count > 0 && string.IsNullOrEmpty(cleaned[^1].Text))
            {
                continue;
            }

            cleaned.Add(item);
        }

        return cleaned;
    }

    /// <summary>
    /// Returns the lyric line active at the given playback position, or null before the first verse / during gaps.
    /// </summary>
    public static LyricLine? FindActiveLine(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        if (lines.Count == 0)
        {
            return null;
        }

        var adjusted = position + VocalLeadOffset;
        if (adjusted < lines[0].Timestamp)
        {
            return null;
        }

        var low = 0;
        var high = lines.Count - 1;
        var best = -1;

        while (low <= high)
        {
            var mid = low + ((high - low) / 2);
            if (lines[mid].Timestamp <= adjusted)
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (best < 0)
        {
            return null;
        }

        return lines[best];
    }
}
