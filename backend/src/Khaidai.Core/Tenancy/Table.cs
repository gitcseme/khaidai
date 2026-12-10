using System.Security.Cryptography;

namespace Khaidai.Core.Tenancy;

/// <summary>
/// A seating place in a Restaurant, found by Guests through its permanent QR code. Staff tell the Guests seated at
/// it its current Table Code, which they enter to order at it.
/// </summary>
public sealed class Table : Entity, IRestaurantOwned
{
    /// <summary>What a Guest is told at a Table a Manager has deleted: its QR code no longer works.</summary>
    public static readonly Refusal NoLongerExists = Refusal.Gone("This table no longer exists.");

    /// <summary>A key's characters: lowercase letters and digits, without those easily misread (0 o 1 l i).</summary>
    private const string KeyAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    public const int KeyLength = 7;

    /// <summary>How many digits a Table Code has.</summary>
    public const int CodeLength = 4;

    public Guid RestaurantId { get; set; }

    public required string Label { get; set; }

    /// <summary>The short, permanent key in the Table's URL (what its QR code encodes).</summary>
    public required string Key { get; set; }

    /// <summary>The current Table Code: 4 digits that Staff tell the Guests seated here.</summary>
    public string Code { get; set; } = NewCode();

    /// <summary>
    /// The visit the Table is on: phones that entered the Table Code join this visit only. It moves on, with a new
    /// Table Code, when the visit's Order closes.
    /// </summary>
    public Guid VisitId { get; set; } = Guid.CreateVersion7();

    /// <summary>When a Manager deleted it; its QR code no longer works, but its past Orders keep it.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>A new Table at a Restaurant, with a fresh key and Table Code.</summary>
    public static Table Add(Guid restaurantId, string label) => new()
    {
        Id = Guid.CreateVersion7(),
        RestaurantId = restaurantId,
        Label = label,
        Key = NewKey(),
    };

    /// <summary>
    /// The Table starts a new visit with a new Table Code, once its Order closed or moved away: the last visit's
    /// phones no longer order to it.
    /// </summary>
    public void StartNewVisit()
    {
        ChangeCode();
        VisitId = Guid.CreateVersion7();
    }

    /// <summary>Gives the Table a Table Code other than the one it has; the visit and its phones stay.</summary>
    public void ChangeCode()
    {
        var code = Code;
        while (Code == code)
        {
            Code = NewCode();
        }
    }

    /// <summary>A random Table Code: 4 digits, "0000" to "9999".</summary>
    public static string NewCode() =>
        RandomNumberGenerator.GetInt32((int)Math.Pow(10, CodeLength)).ToString($"D{CodeLength}");

    /// <summary>A random key, short enough to type from the card under the QR code.</summary>
    public static string NewKey() => RandomNumberGenerator.GetString(KeyAlphabet, KeyLength);
}
