using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Identity;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class Phase3SchemaTests(PostgresFixture db)
{
    private async Task<T> WithContext<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task The_three_team_roles_are_seeded()
    {
        var roles = await WithContext(c => c.Roles.AsNoTracking().Select(r => r.Name!).OrderBy(n => n).ToListAsync());

        roles.ShouldBe([TeamRoles.CoOwner, TeamRoles.Moderator, TeamRoles.Owner]);
    }

    [Theory]
    [InlineData("INSERT INTO integrations (provider, state, scopes, created_at, updated_at) VALUES ('kick', 'connected', ARRAY[]::text[], now(), now())", "ck_integrations_provider")]
    [InlineData("INSERT INTO integrations (provider, state, scopes, created_at, updated_at) VALUES ('youtube', 'broken', ARRAY[]::text[], now(), now())", "ck_integrations_state")]
    public async Task Integration_text_enums_are_checked_by_the_database(string sql, string constraint)
    {
        var error = await Should.ThrowAsync<Exception>(() => WithContext(c => c.Database.ExecuteSqlRawAsync(sql)));
        error.Message.ShouldContain(constraint);
    }
}
