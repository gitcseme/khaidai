using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Khaidai.Core.Sessions;

/// <summary>
/// The random token a device keeps in an httpOnly cookie for a server-side session (or holds in a
/// one-time link). Only its hash is stored, so a database leak signs nobody in.
/// </summary>
public static class SessionToken
{
    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string HashOf(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
