using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Streams;

/// <param name="Added">Days with no stream in the hub, now ended streams with stats.</param>
/// <param name="Updated">Streams that got (or refreshed) Twitch's numbers for their day.</param>
/// <param name="Kept">Streams the hub measured itself; their numbers stay.</param>
/// <param name="SkippedDays">Days with different streams: a day total cannot be split between them.</param>
/// <param name="Merged">Restarted streams (same title, same day) joined into one stream that got the day's numbers.</param>
public sealed record CsvImportResultDto(int Added, int Updated, int Kept, IReadOnlyList<string> SkippedDays, int Merged = 0);

/// <summary>
/// CSV import of past stream stats (D27, D28). Twitch's Creator Dashboard exports "Analytics and Revenue by day": one row
/// per day, no start times or titles. Each streamed day gives its numbers to the one stream of that day (in workspace
/// time), or becomes an ended stream of its own. Columns are found by header name; unknown columns are ignored.
/// </summary>
public sealed class CsvImportService(IAppDbContext db, TimeProvider clock)
{
    public const int MaxBytes = 1024 * 1024;

    private const string Date = "Date";
    private const string AverageViewers = "Average Viewers";
    private const string MaxViewers = "Max Viewers";
    private const string Follows = "Follows";
    private const string MinutesStreamed = "Minutes Streamed";
    private const string ChatMessages = "Chat Messages";
    private static readonly string[] Required = [Date, AverageViewers, MaxViewers, Follows, MinutesStreamed];
    private static readonly string[] DateFormats = ["ddd MMM dd yyyy", "ddd MMM d yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "M/d/yyyy"];

    private sealed record Day(DateOnly Date, decimal Avg, int Peak, int Follows, int Minutes, int Chat);

    public async Task<CsvImportResultDto> ImportAsync(Stream csv, long length, Guid userId, CancellationToken cancellationToken)
    {
        if (length > MaxBytes)
        {
            throw Invalid("The file is larger than 1 MB. Export a shorter period from the Creator Dashboard.");
        }

        using var reader = new StreamReader(csv, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var days = Parse(await reader.ReadToEndAsync(cancellationToken));

        var zone = await db.Workspaces.Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var now = clock.GetUtcNow();
        // A stream today may still be going (or not have its numbers yet); its day is imported on a later run.
        var today = WorkspaceTime.ToLocal(now, zone).Date;
        days = [.. days.Where(d => d.Minutes > 0 && d.Date < today)];
        if (days.Count == 0)
        {
            return new CsvImportResultDto(0, 0, 0, []);
        }

        var from = WorkspaceTime.ToUtc(days.Min(d => d.Date), TimeOnly.MinValue, zone);
        var to = WorkspaceTime.ToUtc(days.Max(d => d.Date).AddDays(1), TimeOnly.MinValue, zone);
        var candidates = await db.Streams
            .Where(s => s.DeletedAt == null && s.StartsAt >= from && s.StartsAt < to
                && (s.Status == BroadcastStatuses.Ended || (s.Status == BroadcastStatuses.Scheduled && s.StartsAt < now)))
            .ToListAsync(cancellationToken);
        var byDay = candidates.ToLookup(s => WorkspaceTime.ToLocal(s.StartsAt, zone).Date);
        var ids = candidates.Select(s => s.Id).ToList();
        var stats = await db.StreamStats.Where(st => ids.Contains(st.StreamId)).ToDictionaryAsync(st => st.StreamId, cancellationToken);
        var measured = (await db.ViewerSamples.Where(v => ids.Contains(v.StreamId)).Select(v => v.StreamId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

        int added = 0, updated = 0, kept = 0, merged = 0;
        var skipped = new List<string>();
        foreach (var day in days.OrderBy(d => d.Date))
        {
            var streams = byDay[day.Date].OrderBy(s => s.StartsAt).ToList();
            if (streams.Count > 1 && IsRestart(streams) && !streams.Any(s => measured.Contains(s.Id)))
            {
                // One stream restarted on Twitch (D28): join the parts, then the day's numbers fit the one stream.
                foreach (var part in streams.Skip(1))
                {
                    streams[0].AbsorbContinuation(part, now);
                    if (stats.Remove(part.Id, out var orphan))
                    {
                        db.StreamStats.Remove(orphan);
                    }
                }

                streams = [streams[0]];
                merged++;
            }

            if (streams.Count > 1)
            {
                skipped.Add(day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                continue;
            }

            if (streams.Count == 0)
            {
                var created = Broadcast.FromCsvDay(day.Date, WorkspaceTime.ToUtc(day.Date, new TimeOnly(12, 0), zone), day.Minutes, userId);
                db.Streams.Add(created);
                db.StreamStats.Add(StreamStats.FromImport(created.Id, day.Avg, day.Peak, day.Follows, day.Chat, day.Minutes, now));
                added++;
                continue;
            }

            var stream = streams[0];
            if (measured.Contains(stream.Id))
            {
                kept++;
                continue;
            }

            if (stream.Status == BroadcastStatuses.Scheduled)
            {
                // A planned stream that was never seen going live: the CSV shows it happened that day.
                stream.MarkBroadcast(Broadcast.CsvKey(day.Date), stream.StartsAt, TimeSpan.FromMinutes(day.Minutes));
            }

            if (stats.TryGetValue(stream.Id, out var existing))
            {
                existing.ReplaceWithImport(day.Avg, day.Peak, day.Follows, day.Chat, day.Minutes, now);
            }
            else
            {
                db.StreamStats.Add(StreamStats.FromImport(stream.Id, day.Avg, day.Peak, day.Follows, day.Chat, day.Minutes, now));
            }

            updated++;
        }

        if (added + updated > 0)
        {
            db.AuditLog.Add(AuditLogEntry.Record(userId, "streams.imported", now, "integration", "twitch-csv"));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new CsvImportResultDto(added, updated, kept, skipped, merged);
    }

    /// <summary>Every part ended and carries the same title (ignoring case and spaces): one stream restarted.</summary>
    private static bool IsRestart(List<Broadcast> streams) =>
        streams.All(s => s.Status == BroadcastStatuses.Ended)
        && streams.Select(s => s.Title.Trim().ToUpperInvariant()).Distinct().Count() == 1;

    /// <summary>Reads the whole file first, so a bad row means nothing is imported.</summary>
    private static List<Day> Parse(string text)
    {
        var rows = CsvRows(text).Where(r => r.Count > 1 || (r.Count == 1 && r[0].Length > 0)).ToList();
        var header = rows.Count == 0 ? [] : rows[0].Select(h => h.Trim()).ToList();
        var missing = Required.Where(c => !header.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count > 0)
        {
            throw Invalid(
                $"The CSV is missing these columns: {string.Join(", ", missing)}. Use the Twitch Creator Dashboard export " +
                "(Analytics, Export data, by day) in English.");
        }

        int Col(string name) => header.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        var (date, avg, peak, follows, minutes, chat) = (Col(Date), Col(AverageViewers), Col(MaxViewers), Col(Follows), Col(MinutesStreamed), Col(ChatMessages));

        var days = new List<Day>();
        for (var i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            var line = i + 1;
            string Cell(int c) => c >= 0 && c < row.Count ? row[c].Trim() : string.Empty;
            if (!DateOnly.TryParseExact(Cell(date), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                throw Invalid($"Row {line}: \"{Cell(date)}\" is not a date.");
            }

            decimal Number(int c, string name) =>
                c < 0 || Cell(c).Length == 0 ? 0
                : decimal.TryParse(Cell(c), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v
                : throw Invalid($"Row {line}: {name} \"{Cell(c)}\" is not a number.");

            days.Add(new Day(
                day,
                Math.Round(Number(avg, AverageViewers), 1),
                (int)Number(peak, MaxViewers),
                (int)Number(follows, Follows),
                (int)Number(minutes, MinutesStreamed),
                (int)Number(chat, ChatMessages)));
        }

        // A day listed twice keeps its last row.
        return [.. days.GroupBy(d => d.Date).Select(g => g.Last())];
    }

    /// <summary>RFC 4180: commas, quoted fields with "" for a quote, CRLF or LF line ends.</summary>
    private static IEnumerable<List<string>> CsvRows(string text)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(ch);
                }
            }
            else if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (ch is '\n' or '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                yield return row;
                row = [];
            }
            else
            {
                field.Append(ch);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            yield return row;
        }
    }

    private static ValidationException Invalid(string message) => new(new Dictionary<string, string[]> { ["file"] = [message] });
}
