using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Infrastructure;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Security;

namespace TroubleCouple.Api.IntegrationTests.Security;

public sealed class KeyRingEncryptionTests
{
    private static readonly string KeyA = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private static readonly string KeyB = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static AesGcmXmlDecryptor DecryptorWith(string key) =>
        new(new ServiceCollection().AddSingleton(Options.Create(new KeyEncryptionOptions { KeyEncryptionKey = key })).BuildServiceProvider());

    private static readonly XElement Secret = new("masterKey", new XElement("value", "super-secret-key-material"));

    [Fact]
    public void Encrypts_the_key_element_and_decrypts_it_back()
    {
        var encrypted = new AesGcmXmlEncryptor(KeyEncryptionOptions.ParseKey(KeyA)).Encrypt(Secret);

        encrypted.EncryptedElement.ToString().ShouldNotContain("super-secret-key-material");
        encrypted.DecryptorType.ShouldBe(typeof(AesGcmXmlDecryptor));
        XNode.DeepEquals(DecryptorWith(KeyA).Decrypt(encrypted.EncryptedElement), Secret).ShouldBeTrue();
    }

    [Fact]
    public void A_different_key_cannot_decrypt()
    {
        var encrypted = new AesGcmXmlEncryptor(KeyEncryptionOptions.ParseKey(KeyA)).Encrypt(Secret);

        Should.Throw<CryptographicException>(() => DecryptorWith(KeyB).Decrypt(encrypted.EncryptedElement));
    }

    [Fact]
    public void Tampering_is_detected()
    {
        var element = new AesGcmXmlEncryptor(KeyEncryptionOptions.ParseKey(KeyA)).Encrypt(Secret).EncryptedElement;
        var bytes = Convert.FromBase64String(element.Value);
        bytes[^1] ^= 0x01;
        element.Value = Convert.ToBase64String(bytes);

        Should.Throw<CryptographicException>(() => DecryptorWith(KeyA).Decrypt(element));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bm90LTMyLWJ5dGVz")]
    [InlineData("not base64 at all!")]
    public void A_missing_or_wrong_size_key_stops_the_app_at_startup(string? key)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Database=x;Username=x;Password=x",
            ["DataProtection:KeyEncryptionKey"] = key,
        }).Build();

        var error = Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(config));
        error.Message.ShouldContain("DataProtection__KeyEncryptionKey");
    }
}

[Collection(DatabaseCollection.Name)]
public sealed class TokenProtectorTests(PostgresFixture db)
{
    [Fact]
    public async Task Tokens_round_trip_and_the_stored_key_ring_is_encrypted()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        _ = factory.Server;
        await using var scope = factory.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();

        var protectedToken = protector.Protect("oauth-access-token-123");

        protectedToken.ShouldNotContain("oauth-access-token-123");
        protector.Unprotect(protectedToken).ShouldBe("oauth-access-token-123");

        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var keys = await context.DataProtectionKeys.AsNoTracking().Select(k => k.Xml!).ToListAsync();
        keys.ShouldNotBeEmpty();
        keys.ShouldAllBe(xml => xml.Contains("encryptedSecret") && xml.Contains(nameof(AesGcmXmlDecryptor)));
    }
}
