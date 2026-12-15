# Usage history chart – design

## Intent
Show, on the main dashboard, how each plan limit (5-hour, weekly, Opus/Sonnet weekly, extra usage, any other limit claude.ai reports) fills over time, how fast it fills, and how the limits compare ("5-hour burns ~6x faster than weekly"). Users want to see pace and whether they will hit a limit before reset.

## Goals
- Record every live fetch, for every limit, and **never delete history** (user decision).
- Collect as much as is useful: percent, reset time, window, severity, active flag, dollars used/limit, extra-usage percent, spend.
- Dashboard chart with two panels: usage % over time (resets visible as drops) and rate (% per hour) per limit; summary line with ratios; range selector (24 h / 7 d / 30 d / All).
- Overlay real tokens/hour from the local Claude Code logs as an optional extra series, shown only from the first recorded sample onward.

## Non-goals
- The chart starts at the first recorded sample; nothing before it is shown or backfilled (user decision).
- No raw plan-limit token counts (claude.ai gives percent only); ratios are percent-per-hour.
- No new chart library, no cloud sync, no export (yet).

## Constraints
- Never lose data: append-only files, one per month, atomic-safe writes, a corrupt line is skipped, not fatal.
- File must not balloon: store a sample only when something changed (any limit's percent/reset) plus a heartbeat every ~10 min so flat stretches are known. Lossless for the chart, small on disk.
- Reuse the existing hand-drawn WPF chart style (`DailyChart`/`HourChart`) and `Palette` colors.

## Approaches
A) Plain line chart, rate in tooltip. B) Two stacked panels + summary + range selector (**chosen**). C) One chart with Usage/Rate toggle.
Chosen B because it shows usage and pace together.

## Design
- `Services/UsageHistoryStore`: appends JSON lines to `%APPDATA%\ClaudeUsageMonitor\history\YYYY-MM.jsonl` (one file per month, old months never touched); `Load(from,to)` reads only the months in the chart range, tolerating bad lines. Called from `MonitorHub.SetLive` on `Ok`.
- `Models/HistorySample`: time, org, per-limit list (label, percent, resetsAt, window, severity, dollars), extra %, spend.
- Rate = percent delta / hours between samples, smoothed over a short window; resets (percent drop, or ResetsAt moves forward) are segment breaks, not negative rates.
- Ratio line = latest smoothed rate of limit A / limit B, shown only when both are above a small threshold.
- New dashboard section with a custom `HistoryChart` control (Canvas), hover tooltip, legend toggles per limit.

## Left to the builder
Exact smoothing window, heartbeat interval, colors, label wording, behavior when history is huge (downsample for drawing only, never on disk), unit tests for rate/reset handling.
