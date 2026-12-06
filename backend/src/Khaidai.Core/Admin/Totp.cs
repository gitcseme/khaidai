using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Khaidai.Core.Admin;

/// <summary>
/// Time-based one-time codes (RFC 6238) as authenticator apps show them: 6 digits from HMAC-SHA1,
/// a new one every 30 seconds. The secret travels as base32, the form authenticator apps read.
/// </summary>
public static class Totp
{
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(30);

    private const int Digits = 6;
    private const int SecretBytes = 20;

    /// <summary>A phone's clock may be off by up to one step either way.</summary>
    private const int StepsOfDrift = 1;

    public static string NewSecret() => Base32.Encode(RandomNumberGenerator.GetBytes(SecretBytes));

    /// <summary>A base32 secret of at least 80 bits, as RFC 4226 asks; ours are 160.</summary>
    public static bool IsWellFormedSecret(string base32Secret)
    {
        try
        {
            return Base32.Decode(base32Secret).Length >= 10;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>The time step <paramref name="code"/> belongs to, near <paramref name="now"/>; null if none.</summary>
    public static long? StepOf(string base32Secret, string code, DateTimeOffset now)
    {
        if (code is not { Length: Digits } || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var key = Base32.Decode(base32Secret);
        var current = now.ToUnixTimeSeconds() / (long)Step.TotalSeconds;

        for (var step = current - StepsOfDrift; step <= current + StepsOfDrift; step++)
        {
            var expected = Encoding.ASCII.GetBytes(Code(key, step));
            if (CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(code)))
            {
                return step;
            }
        }

        return null;
    }

    /// <summary>What an authenticator app reads from the QR code.</summary>
    public static string SetupUri(string email, string base32Secret) =>
        $"otpauth://totp/Khaidai:{Uri.EscapeDataString(email)}?secret={base32Secret}&issuer=Khaidai";

    private static string Code(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & 0x7FFF_FFFF;

        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>RFC 4648 base32, without padding.</summary>
    private static class Base32
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        public static string Encode(byte[] bytes)
        {
            var text = new StringBuilder();
            int buffer = 0, bits = 0;

            foreach (var b in bytes)
            {
                buffer = (buffer << 8) | b;
                bits += 8;

                while (bits >= 5)
                {
                    text.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }

            if (bits > 0)
            {
                text.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            }

            return text.ToString();
        }

        public static byte[] Decode(string text)
        {
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;

            foreach (var c in text.TrimEnd('=').ToUpperInvariant())
            {
                var value = Alphabet.IndexOf(c);
                if (value < 0)
                {
                    throw new FormatException("Not a base32 secret.");
                }

                buffer = (buffer << 5) | value;
                bits += 5;

                if (bits >= 8)
                {
                    bytes.Add((byte)(buffer >> (bits - 8)));
                    bits -= 8;
                }
            }

            return bytes.ToArray();
        }
    }
}
