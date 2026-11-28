using Microsoft.AspNetCore.DataProtection;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Infrastructure.Security;

public sealed class TokenProtector(IDataProtectionProvider provider) : ITokenProtector
{
    // The purpose string isolates these ciphertexts from cookies and antiforgery tokens.
    private readonly IDataProtector _protector = provider.CreateProtector("TroubleCouple.Integrations.Tokens.v1");

    public string Protect(string token) => _protector.Protect(token);

    public string Unprotect(string protectedToken) => _protector.Unprotect(protectedToken);
}
