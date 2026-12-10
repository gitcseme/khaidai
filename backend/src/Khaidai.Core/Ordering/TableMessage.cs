using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// The fixed Table Messages Staff can send with one tap. The apps hold their words in English and Bangla, so each
/// phone reads one in its Guest's language.
/// </summary>
public enum TableMessagePreset
{
    /// <summary>"Your food will be a little late".</summary>
    FoodLate,

    /// <summary>"Please come to the counter".</summary>
    ComeToCounter,

    /// <summary>"The kitchen closes in 15 minutes".</summary>
    KitchenClosingSoon,

    /// <summary>"We're sorry, an item you ordered is no longer available".</summary>
    ItemNoLongerAvailable,
}

/// <summary>
/// A message from the Restaurant to every phone at one Table: a preset or a short text. It belongs to the Table's
/// visit, so it follows the Order when Staff move it, and ends with the visit when the Order closes. Guests read it
/// but can't reply.
/// </summary>
public sealed class TableMessage : Entity, IRestaurantOwned
{
    /// <summary>The longest free text a Table Message may have.</summary>
    public const int MaxTextLength = 160;

    /// <summary>How many Table Messages one Table may be sent within <see cref="LimitWindow"/>.</summary>
    public const int MaxPerTable = 5;

    /// <summary>The window <see cref="MaxPerTable"/> counts over.</summary>
    public static readonly TimeSpan LimitWindow = TimeSpan.FromMinutes(10);

    /// <summary>The limit's name in a refusal.</summary>
    public const string LimitName = "TableMessagesPerTable";

    public Guid RestaurantId { get; set; }

    /// <summary>The Table it was sent from; the limit counts per Table.</summary>
    public Guid TableId { get; set; }

    /// <summary>The Table's visit it was sent to; the visit, not the Table, decides which phones read it.</summary>
    public Guid VisitId { get; set; }

    /// <summary>One of the fixed messages; null for free text.</summary>
    public TableMessagePreset? Preset { get; set; }

    /// <summary>The Staff member's own words; null for a preset.</summary>
    public string? Text { get; set; }

    public DateTimeOffset SentAt { get; set; }

    /// <summary>Who sent it, by name as it was then; for Staff only, never shown to Guests.</summary>
    public Guid SentByStaffId { get; set; }

    public required string SentByName { get; set; }
}
