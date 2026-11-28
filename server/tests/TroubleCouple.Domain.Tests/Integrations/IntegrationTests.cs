using Shouldly;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Domain.Tests.Integrations;

public sealed class IntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Connect_stores_the_account_scopes_and_protected_tokens()
    {
        var by = Guid.CreateVersion7();
        var twitch = Integration.Create(Providers.Twitch);

        twitch.Connect("12345", "troublecouple", ["channel:manage:schedule"], "enc-access", "enc-refresh", Now.AddHours(4), by, Now);

        twitch.State.ShouldBe(IntegrationStates.Connected);
        twitch.ExternalAccountId.ShouldBe("12345");
        twitch.ExternalAccountName.ShouldBe("troublecouple");
        twitch.Scopes.ShouldBe(["channel:manage:schedule"]);
        twitch.AccessTokenProtected.ShouldBe("enc-access");
        twitch.RefreshTokenProtected.ShouldBe("enc-refresh");
        twitch.TokenExpiresAt.ShouldBe(Now.AddHours(4));
        twitch.ConnectedByUserId.ShouldBe(by);
        twitch.ConnectedAt.ShouldBe(Now);
        twitch.LastErrorCode.ShouldBeNull();
    }

    [Fact]
    public void A_new_integration_is_disconnected()
    {
        Integration.Create(Providers.Discord).State.ShouldBe(IntegrationStates.Disconnected);
    }

    [Fact]
    public void Unknown_providers_are_rejected()
    {
        Should.Throw<ArgumentException>(() => Integration.Create("kick")).ParamName.ShouldBe("provider");
    }
}
