using ClaudeUsageMonitor.Models;

namespace ClaudeUsageMonitor.Services;

/// <summary>
/// Turns recorded samples into per-limit series with resets marked and a smoothed rate in percent per hour.
/// </summary>
public static class UsageHistoryMath
{
    /// <summary>The time over which the rate is measured.</summary>
    public static readonly TimeSpan RateWindow = TimeSpan.FromHours(1);

    /// <summary>A gap longer than this means the app was not running; the line is cut there.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan ResetShift = TimeSpan.FromMinutes(5);

    /// <summary>Builds one series per limit label, ordered by label.</summary>
    /// <param name="samples">Samples in time order.</param>
    public static IReadOnlyList<HistorySeries> Build(IEnumerable<HistorySample> samples)
    {
        var byLabel = new SortedDictionary<string, List<(DateTimeOffset Time, HistoryLimit Limit)>>(StringComparer.Ordinal);
        foreach (var sample in samples)
        {
            foreach (var limit in sample.Limits)
            {
                if (!byLabel.TryGetValue(limit.Label, out var list))
                {
                    byLabel[limit.Label] = list = new();
                }

                list.Add((sample.Time, limit));
            }
        }

        return byLabel.Select(kv => new HistorySeries(kv.Key, BuildPoints(kv.Value))).ToList();
    }

    private static List<HistoryPoint> BuildPoints(List<(DateTimeOffset Time, HistoryLimit Limit)> raw)
    {
        var points = new List<HistoryPoint>(raw.Count);
        var segmentStart = 0;
        for (var i = 0; i < raw.Count; i++)
        {
            var (time, limit) = raw[i];
            var isBreak = i == 0;
            if (i > 0)
            {
                var (prevTime, prev) = raw[i - 1];
                isBreak = time - prevTime > MaxGap ||
                          limit.Percent < prev.Percent - 0.5 ||
                          (limit.ResetsAt is { } r && prev.ResetsAt is { } pr && r - pr > ResetShift);
            }

            if (isBreak)
            {
                segmentStart = i;
            }

            // Rate: change since the earliest point in the last hour of this segment (at least the previous point).
            var rate = double.NaN;
            if (i > segmentStart)
            {
                var j = i - 1;
                while (j > segmentStart && time - raw[j - 1].Time <= RateWindow)
                {
                    j--;
                }

                var hours = (time - raw[j].Time).TotalHours;
                if (hours > 0)
                {
                    rate = Math.Max(0, (limit.Percent - raw[j].Limit.Percent) / hours);
                }
            }

            points.Add(new HistoryPoint(time, limit.Percent, rate, isBreak));
        }

        return points;
    }

    /// <summary>
    /// Describes the current pace of each limit and how the fastest compares with the others.
    /// Returns null when no limit has moved lately.
    /// </summary>
    /// <param name="series">The series from <see cref="Build"/>.</param>
    /// <param name="now">The current time; limits with no point in the last hour are ignored.</param>
    public static string? DescribePace(IReadOnlyList<HistorySeries> series, DateTimeOffset now)
    {
        var rates = series
            .Select(s => (s.Label, Last: s.Points.Count > 0 ? s.Points[^1] : null))
            .Where(x => x.Last is { } p && now - p.Time <= RateWindow && !double.IsNaN(p.Rate) && p.Rate >= 0.05)
            .Select(x => (x.Label, Rate: x.Last!.Rate))
            .OrderByDescending(x => x.Rate)
            .ToList();
        if (rates.Count == 0)
        {
            return null;
        }

        var text = "Pace now: " + string.Join(" · ", rates.Select(x => $"{x.Label} {x.Rate:0.##}%/h"));
        if (rates.Count > 1)
        {
            text += ". " + rates[0].Label + " is using up its limit " +
                    string.Join(", ", rates.Skip(1).Select(x => $"≈{rates[0].Rate / x.Rate:0.#}× as fast as {x.Label}")) + ".";
        }

        return text;
    }
}
