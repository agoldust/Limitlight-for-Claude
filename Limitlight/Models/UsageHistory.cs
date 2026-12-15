namespace ClaudeUsageMonitor.Models;

/// <summary>One limit as recorded in a history sample.</summary>
/// <param name="Label">The limit's name, such as "Weekly (all models)".</param>
/// <param name="Percent">How much of the limit was used, from 0 to 100.</param>
/// <param name="ResetsAt">When the limit resets, or null.</param>
/// <param name="WindowHours">The length of the limit's window in hours, or null.</param>
/// <param name="Severity">The severity claude.ai reported, or null.</param>
/// <param name="UsedDollars">Dollars used against the limit, or null.</param>
/// <param name="LimitDollars">Dollar size of the limit, or null.</param>
public sealed record HistoryLimit(
    string Label,
    double Percent,
    DateTimeOffset? ResetsAt,
    double? WindowHours = null,
    string? Severity = null,
    decimal? UsedDollars = null,
    decimal? LimitDollars = null);

/// <summary>All limits seen in one successful live fetch. One line in a history file.</summary>
/// <param name="Time">When the data was fetched.</param>
/// <param name="Limits">Every limit claude.ai reported, including the extra-usage gauge.</param>
/// <param name="Organization">The organization name, or null.</param>
/// <param name="SpendUsed">Spend for the current period, or null.</param>
public sealed record HistorySample(
    DateTimeOffset Time,
    IReadOnlyList<HistoryLimit> Limits,
    string? Organization = null,
    decimal? SpendUsed = null);

/// <summary>One point of a limit's history.</summary>
/// <param name="Time">When it was recorded.</param>
/// <param name="Percent">Percent of the limit used.</param>
/// <param name="Rate">Percent per hour over the last hour, or NaN when unknown (first point after a reset or gap).</param>
/// <param name="Break">True when the line must not connect to the previous point (limit reset, or the app was off).</param>
public sealed record HistoryPoint(DateTimeOffset Time, double Percent, double Rate, bool Break);

/// <summary>The history of one limit, ready to draw.</summary>
/// <param name="Label">The limit's name.</param>
/// <param name="Points">Points in time order.</param>
public sealed record HistorySeries(string Label, IReadOnlyList<HistoryPoint> Points);
