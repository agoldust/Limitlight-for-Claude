using System.IO;
using System.Text.Json;
using ClaudeUsageMonitor.Models;

namespace ClaudeUsageMonitor.Services;

/// <summary>
/// Keeps every live fetch as a line of JSON in %APPDATA%\ClaudeUsageMonitor\history\YYYY-MM.jsonl, one file per month.
/// Nothing is ever deleted or rewritten. A sample is written only when a limit changed, plus one every
/// <see cref="Heartbeat"/> so flat stretches are known. Use on the UI thread.
/// </summary>
public static class UsageHistoryStore
{
    /// <summary>How often a sample is written even when nothing changed.</summary>
    public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions Json = new();
    private static HistorySample? _last;
    private static bool _lastLoaded;

    /// <summary>The folder that holds the monthly files.</summary>
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeUsageMonitor", "history");

    private static string FileFor(DateTimeOffset time) => Path.Combine(Folder, $"{time.LocalDateTime:yyyy-MM}.jsonl");

    /// <summary>Records the limits of one successful fetch, unless they are the same as the last sample and it is recent.</summary>
    /// <param name="limits">The limits to record, including the extra-usage gauge.</param>
    /// <param name="usage">The fetch they came from.</param>
    public static void Record(IReadOnlyList<LimitUsage> limits, LiveUsage usage)
    {
        try
        {
            if (limits.Count == 0)
            {
                return;
            }

            if (!_lastLoaded)
            {
                _last = Load(usage.FetchedAt.AddDays(-2), usage.FetchedAt).LastOrDefault();
                _lastLoaded = true;
            }

            var sample = new HistorySample(
                usage.FetchedAt,
                limits.Select(l => new HistoryLimit(l.Label, l.Percent, l.ResetsAt, l.Window?.TotalHours, l.Severity, l.UsedDollars, l.LimitDollars)).ToList(),
                usage.OrganizationName,
                usage.Spend?.Used);
            if (_last is not null && !HasChanged(_last, sample) && sample.Time - _last.Time < Heartbeat)
            {
                return;
            }

            Directory.CreateDirectory(Folder);
            File.AppendAllText(FileFor(sample.Time), JsonSerializer.Serialize(sample, Json) + Environment.NewLine);
            _last = sample;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DebugLog.Write($"History: could not save ({ex.GetType().Name})");
        }
    }

    private static bool HasChanged(HistorySample a, HistorySample b) =>
        a.Limits.Count != b.Limits.Count ||
        a.Limits.Zip(b.Limits).Any(p => p.First.Label != p.Second.Label || p.First.Percent != p.Second.Percent ||
                                        (p.First.ResetsAt is null) != (p.Second.ResetsAt is null) ||
                                        (p.First.ResetsAt is { } r1 && p.Second.ResetsAt is { } r2 && (r2 - r1).Duration() > TimeSpan.FromMinutes(5)));

    /// <summary>Reads the samples between two times from the monthly files. Unreadable lines are skipped.</summary>
    /// <param name="from">The start of the range.</param>
    /// <param name="to">The end of the range.</param>
    public static List<HistorySample> Load(DateTimeOffset from, DateTimeOffset to)
    {
        var samples = new List<HistorySample>();
        try
        {
            if (!Directory.Exists(Folder))
            {
                return samples;
            }

            var first = $"{from.LocalDateTime:yyyy-MM}";
            var last = $"{to.LocalDateTime:yyyy-MM}";
            foreach (var file in Directory.GetFiles(Folder, "*.jsonl").OrderBy(f => f, StringComparer.Ordinal))
            {
                var month = Path.GetFileNameWithoutExtension(file);
                if (string.CompareOrdinal(month, first) < 0 || string.CompareOrdinal(month, last) > 0)
                {
                    continue;
                }

                foreach (var line in File.ReadLines(file))
                {
                    try
                    {
                        if (JsonSerializer.Deserialize<HistorySample>(line, Json) is { } s && s.Time >= from && s.Time <= to)
                        {
                            samples.Add(s);
                        }
                    }
                    catch (JsonException)
                    {
                        // A half-written or damaged line costs only that sample.
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DebugLog.Write($"History: could not read ({ex.GetType().Name})");
        }

        return samples.OrderBy(s => s.Time).ToList();
    }
}
