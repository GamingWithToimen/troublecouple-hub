using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class Phase4SchemaTests(PostgresFixture db)
{
    private async Task<T> WithContext<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Streams_use_the_system_xmin_column_instead_of_a_real_one()
    {
        var columns = await WithContext(c => c.Database
            .SqlQuery<string>($"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'streams'")
            .ToListAsync());

        columns.ShouldNotContain("xmin");
        columns.ShouldContain("sync_status");
    }

    [Theory]
    [InlineData("UPDATE streams SET status = 'paused'", "ck_streams_status")]
    [InlineData("UPDATE streams SET duration_min = 30", "ck_streams_duration")]
    [InlineData("UPDATE outbox_messages SET status = 'lost'", "ck_outbox_messages_status")]
    public async Task Stream_and_outbox_rules_are_checked_by_the_database(string update, string constraint)
    {
        // The checks only fire for rows, so insert one of each first.
        const string seed = """
            INSERT INTO categories (id, twitch_category_id, name, box_art_url, last_seen_at, created_at, updated_at)
            VALUES ('00000000-0000-0000-0000-0000000000c1', 'schema-test', 'x', '', now(), now(), now()) ON CONFLICT DO NOTHING;
            INSERT INTO streams (id, title, category_id, starts_at, duration_min, status, description, tags, post_discord_alert, sync_status, created_by_user_id, created_at, updated_at)
            VALUES ('00000000-0000-0000-0000-0000000000a1', 't', '00000000-0000-0000-0000-0000000000c1', now(), 180, 'draft', '', ARRAY[]::text[], true, 'not_synced', (SELECT id FROM users LIMIT 1), now(), now()) ON CONFLICT DO NOTHING;
            INSERT INTO outbox_messages (id, type, payload, status, attempts, next_attempt_at, created_at)
            VALUES ('00000000-0000-0000-0000-0000000000b1', 't', '{{}}', 'pending', 0, now(), now()) ON CONFLICT DO NOTHING;
            """;
        await using (var factory = new HubFactory(db.ConnectionString))
        {
            (await factory.CreateSignedInClientAsync()).Dispose(); // a user to own the stream
        }

        await WithContext(c => c.Database.ExecuteSqlRawAsync(seed));

        var error = await Should.ThrowAsync<Exception>(() => WithContext(c => c.Database.ExecuteSqlRawAsync(update)));
        error.Message.ShouldContain(constraint);
    }
}
