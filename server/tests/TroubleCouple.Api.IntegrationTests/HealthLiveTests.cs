using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

public sealed class HealthLiveTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Live_endpoint_answers_without_authentication_and_reveals_no_details()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }
}
