using System.Security.Cryptography;

namespace Khaidai.Core;

/// <summary>A secret people type (a Staff PIN, a Khaidai Admin password), stored only as a salted PBKDF2 hash.</summary>
public static class SecretHash
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const string Version = "v1";

    public static string Hash(string secret, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(secret, salt, iterations);

        return $"{Version}.{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    /// <summary>
    /// Checks <paramref name="secret"/> against <paramref name="stored"/>. With nothing stored it checks against
    /// <paramref name="decoy"/> and fails, so an unknown account takes as long as a known one.
    /// </summary>
    public static bool Matches(string secret, string? stored, string decoy)
    {
        var parts = (stored ?? decoy).Split('.');
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Derive(secret, salt, int.Parse(parts[1]));

        return stored is not null && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static byte[] Derive(string secret, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, HashBytes);
}
