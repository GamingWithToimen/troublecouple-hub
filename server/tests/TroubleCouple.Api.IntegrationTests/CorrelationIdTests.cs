using System.Net;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class CorrelationIdTests(PostgresFixture db)
{
    [Fact]
    public async Task Every_response_carries_a_correlation_id()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        response.Headers.TryGetValues("X-Correlation-Id", out var values).ShouldBeTrue();
        values!.Single().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_valid_incoming_correlation_id_is_kept()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-Id", "abc-123_DEF");

        var response = await client.SendAsync(request);

        response.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("abc-123_DEF");
    }

    [Theory]
    [InlineData("has spaces in it")]
    [InlineData("<script>")]
    [InlineData("this-value-is-way-too-long-to-be-a-reasonable-correlation-identifier-for-logs")]
    public async Task An_unsafe_incoming_correlation_id_is_replaced(string incoming)
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", incoming);

        var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("X-Correlation-Id").Single().ShouldNotBe(incoming);
    }
}
