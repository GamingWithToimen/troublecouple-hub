using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

/// <summary>
/// The #stream-schedule post (integrations.md §2.4): one bot message listing the next 7 days, edited when the schedule
/// changes. Changes are queued after the 7-second Undo window and merged while one is pending.
/// </summary>
public static class DiscordSchedule
{
    public const string Type = "discord.schedule.refresh";

    public static async Task QueueAsync(IAppDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Nothing to keep up to date while Discord is not connected; connecting does not post a schedule by itself.
        if (!await db.Integrations.AnyAsync(i => i.Provider == Domain.Integrations.Providers.Discord && i.State == Domain.Integrations.IntegrationStates.Connected, cancellationToken))
        {
            return;
        }

        var pending = db.OutboxMessages.Local.Any(m => m.Type == Type && m.Status == OutboxStatuses.Pending)
            || await db.OutboxMessages.AnyAsync(m => m.Type == Type && m.Status == OutboxStatuses.Pending, cancellationToken);
        if (!pending)
        {
            db.OutboxMessages.Add(OutboxMessage.Create(Type, null, null, "{}", now, Streams.TwitchSchedule.UndoWindow));
        }
    }
}

public sealed class DiscordScheduleHandler(IAppDbContext db, IDiscordApi discord, TimeProvider clock) : IOutboxHandler
{
    public string Type => DiscordSchedule.Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!await db.Integrations.AnyAsync(i => i.Provider == Domain.Integrations.Providers.Discord && i.State == Domain.Integrations.IntegrationStates.Connected, cancellationToken))
        {
            return;
        }

        var settings = await db.DiscordNotificationSettings.SingleAsync(cancellationToken);
        if (!settings.OnScheduleChange || settings.ScheduleChannelId is not { } channelId)
        {
            return;
        }

        var text = await RenderAsync(cancellationToken);
        var outgoing = new DiscordOutgoingMessage(string.Empty, new DiscordEmbed("Stream schedule", text, null, null), DiscordMention.Parse(DiscordMention.None), Nonce: DiscordConnection.Nonce(message.Id));
        await DiscordConnection.GuardAsync(db, discord, async () =>
        {
            if (settings.ScheduleMessageId is { } messageId)
            {
                try
                {
                    await discord.EditMessageAsync(channelId, messageId, outgoing, cancellationToken);
                    return;
                }
                catch (DiscordApiException e) when (e.Status == 404)
                {
                    // Someone deleted the post: start a new one.
                }
            }

            settings.SetScheduleMessage(await discord.PostMessageAsync(channelId, outgoing, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>"**Fri 27 Nov** · 20:00 · It Takes Two finale (It Takes Two)" per stream, in the workspace time zone. Drafts never appear.</summary>
    private async Task<string> RenderAsync(CancellationToken cancellationToken)
    {
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var until = now.AddDays(7);
        var streams = await db.Streams.AsNoTracking()
            .Where(s => s.Status == BroadcastStatuses.Scheduled && s.DeletedAt == null && s.StartsAt >= now && s.StartsAt < until)
            .OrderBy(s => s.StartsAt).Select(s => new { s.Title, s.StartsAt, s.CategoryId }).ToListAsync(cancellationToken);
        if (streams.Count == 0)
        {
            return "No streams planned in the next 7 days.";
        }

        var ids = streams.Select(s => s.CategoryId).ToList();
        var games = await db.Categories.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var text = new StringBuilder();
        foreach (var s in streams)
        {
            var (date, time) = WorkspaceTime.ToLocal(s.StartsAt, zone);
            var game = s.CategoryId is { } c && games.TryGetValue(c, out var name) ? $" ({name})" : string.Empty;
            text.Append(CultureInfo.InvariantCulture, $"**{date.ToString("ddd d MMM", CultureInfo.InvariantCulture)}** · {time.ToString("HH:mm", CultureInfo.InvariantCulture)} · {s.Title}{game}\n");
        }

        return text.ToString().TrimEnd();
    }
}
