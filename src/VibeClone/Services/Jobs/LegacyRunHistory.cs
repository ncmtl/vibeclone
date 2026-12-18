using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace VibeClone.Services.Jobs;

/// <summary>
/// History of runs.json version 2: one display line per run, "date|outcome|duration|detail", newest first, e.g.
/// "07/12 09:30|Erreur|8 s|injoignable" (no year; files and size unknown). Turned into <see cref="JobRunRecord"/>s.
/// </summary>
public static partial class LegacyRunHistory
{
    /// <summary>
    /// Replaces the text lines of a version 2 run state's "History" by records, in place. The year of each line is
    /// found back from "LastRun" (the newest run), going one year back whenever a line is later than the one after it.
    /// Lines that cannot be read are dropped.
    /// </summary>
    public static void Upgrade(JsonObject entry, DateTime today)
    {
        if (entry["History"] is not JsonArray lines) return;
        DateTime? lastRun = entry["LastRun"] is JsonValue value && value.TryGetValue<DateTime>(out var when) ? when : null;
        var records = new JsonArray();
        foreach (var record in Parse(lines, lastRun ?? today))
            records.Add(JsonSerializer.SerializeToNode(record, JobJson.Options));
        entry["History"] = records;
    }

    /// <summary>The records of these lines (newest first), <paramref name="newest"/> being the time of the first one or later.</summary>
    public static List<JobRunRecord> Parse(IEnumerable<JsonNode?> lines, DateTime newest)
    {
        var records = new List<JobRunRecord>();
        var year = newest.Year;
        DateTime? later = newest;
        foreach (var node in lines)
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var line)) continue;
            var cells = line.Split('|');
            var date = Line().Match(cells[0]);
            if (!date.Success || cells.Length < 2) continue;
            int Number(string group) => int.Parse(date.Groups[group].Value, CultureInfo.InvariantCulture);
            DateTime? ended = At(year, Number("month"), Number("day"), Number("hour"), Number("minute"));
            if (ended > later) ended = At(--year, Number("month"), Number("day"), Number("hour"), Number("minute"));
            if (ended is null) continue;   // 29/02 of a year without one
            later = ended;

            var result = Result(cells[1]);
            var detail = cells.Length > 3 ? cells[3] : "";
            records.Add(new JobRunRecord
            {
                Ended = ended.Value,
                Duration = cells.Length > 2 ? Duration(cells[2]) : null,
                Result = result,
                Errors = result == RunResult.Warning && Errors().Match(detail) is { Success: true } errors
                    ? int.Parse(errors.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
                Percent = result == RunResult.Interrupted && Percent().Match(detail) is { Success: true } percent
                    ? int.Parse(percent.Groups[1].Value, CultureInfo.InvariantCulture)
                    : result is RunResult.Success or RunResult.Warning ? 100 : 0,
                Message = result == RunResult.Error && detail != "" ? detail : null,
            });
        }
        return records;
    }

    /// <summary>Outcome of a line: "Succès", "Avertissement", "Interrompu", "Erreur"; anything else is a warning.</summary>
    public static RunResult Result(string outcome) => outcome switch
    {
        "Succès" => RunResult.Success,
        "Interrompu" => RunResult.Interrupted,
        "Erreur" => RunResult.Error,
        _ => RunResult.Warning,
    };

    /// <summary>Duration of a line: "8 s", "2 min", "1 h 05"; null for "—" or anything else.</summary>
    public static TimeSpan? Duration(string text)
    {
        var match = DurationText().Match(text);
        if (!match.Success) return null;
        int Value(string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
        if (match.Groups["s"].Success) return TimeSpan.FromSeconds(Value("s"));
        if (match.Groups["min"].Success) return TimeSpan.FromMinutes(Value("min"));
        return TimeSpan.FromHours(Value("h")) + TimeSpan.FromMinutes(Value("hmin"));
    }

    private static DateTime? At(int year, int month, int day, int hour, int minute)
    {
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59)
            return null;
        return new DateTime(year, month, day, hour, minute, 0);
    }

    [GeneratedRegex(@"^(?<day>\d{2})/(?<month>\d{2}) (?<hour>\d{2}):(?<minute>\d{2})$")]
    private static partial Regex Line();

    [GeneratedRegex(@"^(?:(?<s>\d+) s|(?<min>\d+) min|(?<h>\d+) h (?<hmin>\d{2}))$")]
    private static partial Regex DurationText();

    [GeneratedRegex(@"terminé avec (\d+) erreur")]
    private static partial Regex Errors();

    [GeneratedRegex(@"^(\d+) % effectué$")]
    private static partial Regex Percent();
}
