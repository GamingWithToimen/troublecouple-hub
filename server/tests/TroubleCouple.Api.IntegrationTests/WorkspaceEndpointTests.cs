using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class WorkspaceEndpointTests(PostgresFixture db)
{
    private sealed record WorkspaceResponse(string Name, string TimeZone, string TwitchChannelLogin);

    [Fact]
    public async Task Returns_the_workspace_from_the_database_as_camel_case_json()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = await factory.CreateSignedInClientAsync();

        var response = await client.GetAsync(new Uri("/api/workspace", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("\"twitchChannelLogin\":\"troublecouple\"");
        var body = await response.Content.ReadFromJsonAsync<WorkspaceResponse>();
        body.ShouldBe(new WorkspaceResponse("TroubleCouple", "Europe/Amsterdam", "troublecouple"));
    }
}
