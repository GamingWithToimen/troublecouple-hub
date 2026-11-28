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

public sealed class IntegrationLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);

    private static Integration Connected()
    {
        var twitch = Integration.Create(Providers.Twitch);
        twitch.Connect("1357020422", "troublecouple2418", ["channel:manage:schedule"], "enc-access", "enc-refresh", Now.AddHours(4), Guid.CreateVersion7(), Now);
        return twitch;
    }

    [Fact]
    public void Refreshed_tokens_replace_the_old_ones_and_clear_an_error()
    {
        var twitch = Connected();
        twitch.MarkError("token_invalid", "Twitch sign-in expired");

        twitch.ReplaceTokens("enc-new", "enc-new-refresh", Now.AddHours(8));

        twitch.State.ShouldBe(IntegrationStates.Connected);
        twitch.AccessTokenProtected.ShouldBe("enc-new");
        twitch.RefreshTokenProtected.ShouldBe("enc-new-refresh");
        twitch.LastErrorMessage.ShouldBeNull();
    }

    [Fact]
    public void Errors_keep_the_reason_for_the_card()
    {
        var twitch = Connected();

        twitch.MarkError("token_invalid", "Twitch sign-in expired");

        twitch.State.ShouldBe(IntegrationStates.Error);
        twitch.LastErrorCode.ShouldBe("token_invalid");
        twitch.LastErrorMessage.ShouldBe("Twitch sign-in expired");
    }

    [Fact]
    public void Disconnect_is_immediate_but_keeps_the_token_until_it_is_revoked()
    {
        var twitch = Connected();

        twitch.Disconnect();

        twitch.State.ShouldBe(IntegrationStates.Disconnected);
        twitch.AccessTokenProtected.ShouldBe("enc-access");

        twitch.Restore();
        twitch.State.ShouldBe(IntegrationStates.Connected);
    }

    [Fact]
    public void After_revocation_there_is_nothing_to_restore()
    {
        var twitch = Connected();
        twitch.Disconnect();

        twitch.ClearTokens();

        twitch.AccessTokenProtected.ShouldBeNull();
        twitch.RefreshTokenProtected.ShouldBeNull();
        Should.Throw<InvalidOperationException>(twitch.Restore);
    }

    [Fact]
    public void A_successful_check_records_the_sync_time()
    {
        var twitch = Connected();

        twitch.MarkSynced(Now.AddHours(1));

        twitch.LastSyncAt.ShouldBe(Now.AddHours(1));
    }
}
