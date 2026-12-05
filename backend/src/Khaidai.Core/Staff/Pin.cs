using System.Security.Cryptography;

namespace Khaidai.Core.Staff;

/// <summary>A Staff PIN: exactly 4 digits, stored only as a salted PBKDF2 hash and never shown.</summary>
public static class Pin
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Iterations = 100_000;
    private const string Version = "v1";

    /// <summary>Compared against when the phone number is unknown, so both cases take as long.</summary>
    private static readonly string Decoy = Hash("0000");

    public static bool IsWellFormed(string? pin) => pin is { Length: 4 } && pin.All(char.IsAsciiDigit);

    public static string Hash(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(pin, salt, Iterations);

        return $"{Version}.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Matches(string pin, string? stored)
    {
        var parts = (stored ?? Decoy).Split('.');
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Derive(pin, salt, int.Parse(parts[1]));

        return stored is not null && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static byte[] Derive(string pin, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, HashBytes);
}
