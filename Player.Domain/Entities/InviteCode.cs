using System.Security.Cryptography;

namespace Player.Domain.Entities;

/// <summary>The code of a lobby: short enough to read out, with no look-alike characters.</summary>
public static class InviteCode
{
    public const int Length = 6;
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    // shortcut: no collision check, 31^6 codes and a unique index; add a retry if lobbies reach millions.
    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>The code as typed: trimmed and upper-cased. Null when it cannot be a code.</summary>
    public static string? Normalize(string? typed)
    {
        string code = typed?.Trim().ToUpperInvariant() ?? string.Empty;
        return code.Length == Length && code.All(Alphabet.Contains) ? code : null;
    }
}
