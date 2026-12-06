namespace Khaidai.Core.Staff;

/// <summary>A Staff PIN: exactly 4 digits, stored only as a salted hash and never shown.</summary>
public static class Pin
{
    private const int Iterations = 100_000;

    /// <summary>Compared against when the phone number is unknown, so both cases take as long.</summary>
    private static readonly string Decoy = Hash("0000");

    public static bool IsWellFormed(string? pin) => pin is { Length: 4 } && pin.All(char.IsAsciiDigit);

    public static string Hash(string pin) => SecretHash.Hash(pin, Iterations);

    public static bool Matches(string pin, string? stored) => SecretHash.Matches(pin, stored, Decoy);
}
