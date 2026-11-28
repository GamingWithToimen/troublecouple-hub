using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TroubleCouple.Infrastructure.Security;

/// <summary>
/// Encrypts the Data Protection key ring at rest with AES-256-GCM and a key from the environment, so a copy of the
/// database alone cannot decrypt stored platform tokens (architecture.md §8).
/// </summary>
public sealed class AesGcmXmlEncryptor(byte[] key) : IXmlEncryptor
{
    internal const string ElementName = "encryptedSecret";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        ArgumentNullException.ThrowIfNull(plaintextElement);
        var plaintext = Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting));
        var output = new byte[NonceSize + plaintext.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plaintext, output.AsSpan(NonceSize, plaintext.Length), output.AsSpan(NonceSize + plaintext.Length, TagSize));
        }

        return new EncryptedXmlInfo(new XElement(ElementName, Convert.ToBase64String(output)), typeof(AesGcmXmlDecryptor));
    }

    internal static XElement Decrypt(byte[] key, XElement encryptedElement)
    {
        var input = Convert.FromBase64String(encryptedElement.Value);
        if (input.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("The encrypted key ring element is too short.");
        }

        var cipherLength = input.Length - NonceSize - TagSize;
        var plaintext = new byte[cipherLength];
        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize, cipherLength), input.AsSpan(NonceSize + cipherLength, TagSize), plaintext);
        }

        return XElement.Parse(Encoding.UTF8.GetString(plaintext));
    }
}

/// <summary>Created by Data Protection through its service-provider constructor when it reads an encrypted key.</summary>
public sealed class AesGcmXmlDecryptor(IServiceProvider services) : IXmlDecryptor
{
    public XElement Decrypt(XElement encryptedElement)
    {
        ArgumentNullException.ThrowIfNull(encryptedElement);
        var options = services.GetRequiredService<IOptions<KeyEncryptionOptions>>().Value;
        return AesGcmXmlEncryptor.Decrypt(KeyEncryptionOptions.ParseKey(options.KeyEncryptionKey), encryptedElement);
    }
}
