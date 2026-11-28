namespace TroubleCouple.Application.Abstractions;

/// <summary>Encrypts platform tokens (Twitch, Discord) before they are stored (architecture.md §8).</summary>
public interface ITokenProtector
{
    string Protect(string token);

    string Unprotect(string protectedToken);
}
