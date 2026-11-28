namespace TroubleCouple.Infrastructure.Security;

/// <summary>Bound from the <c>DataProtection</c> section; the key comes from the environment, never the repository.</summary>
public sealed class KeyEncryptionOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Base64 of 32 random bytes (AES-256). Generate with: openssl rand -base64 32.</summary>
    public string? KeyEncryptionKey { get; set; }

    /// <summary>Decodes and checks the key; the message names the environment variable to set.</summary>
    public static byte[] ParseKey(string? value)
    {
        const string help = "Set DataProtection__KeyEncryptionKey to base64 of 32 random bytes (openssl rand -base64 32).";
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"DataProtection__KeyEncryptionKey is not configured. {help}");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"DataProtection__KeyEncryptionKey is not valid base64. {help}");
        }

        return key.Length == 32
            ? key
            : throw new InvalidOperationException($"DataProtection__KeyEncryptionKey must be 32 bytes, got {key.Length}. {help}");
    }
}
