using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class DatabaseBaselineTests(PostgresFixture db)
{
    [Fact]
    public async Task All_migrations_are_applied_on_startup()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_single_workspace_row_is_seeded()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var workspace = await context.Workspaces.AsNoTracking().SingleAsync();

        workspace.Name.ShouldBe("TroubleCouple");
        workspace.TimeZone.ShouldBe("Europe/Amsterdam");
        workspace.TwitchChannelLogin.ShouldBe("troublecouple");
    }

    [Theory]
    [InlineData("workspace")]
    [InlineData("users")]
    [InlineData("roles")]
    [InlineData("user_roles")]
    [InlineData("user_logins")]
    [InlineData("user_claims")]
    [InlineData("user_tokens")]
    [InlineData("role_claims")]
    [InlineData("data_protection_keys")]
    [InlineData("user_preferences")]
    [InlineData("notification_preferences")]
    [InlineData("integrations")]
    [InlineData("audit_log")]
    [InlineData("categories")]
    [InlineData("streams")]
    [InlineData("outbox_messages")]
    [InlineData("stream_viewer_samples")]
    [InlineData("stream_stats")]
    [InlineData("channel_daily_stats")]
    public async Task Tables_use_the_snake_case_names_from_database_md(string table)
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var exists = await context.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'public' AND table_name = {table}) AS \"Value\"")
            .SingleAsync();

        exists.ShouldBeTrue();
    }

    [Fact]
    public async Task Saving_a_change_sets_updated_at_from_the_clock()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        var later = new DateTimeOffset(2026, 11, 29, 9, 30, 0, TimeSpan.Zero);
        factory.Clock.SetUtcNow(later);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspace = await context.Workspaces.SingleAsync();
            workspace.Rename("TroubleCouple HQ");
            await context.SaveChangesAsync();
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspace = await context.Workspaces.AsNoTracking().SingleAsync();
            workspace.UpdatedAt.ShouldBe(later);
            workspace.CreatedAt.ShouldBeLessThan(later);
        }

        // Other tests in this collection share the database; put the seeded name back.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await context.Workspaces.SingleAsync()).Rename("TroubleCouple");
            await context.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Team_role_only_accepts_the_three_known_values()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var insert = () => context.Database.ExecuteSqlRawAsync(
            "INSERT INTO users (id, display_name, team_role, created_at, updated_at, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count) " +
            "VALUES (gen_random_uuid(), 'x', 'admin', now(), now(), false, false, false, false, 0)");

        var error = await Should.ThrowAsync<Exception>(insert);
        error.Message.ShouldContain("ck_users_team_role");
    }
}
