using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A phone (its device token) that entered a Table's Table Code: it is joined to the Table for that visit, so it
/// stays joined through refreshes and dropped connections until the visit's Order closes.
/// </summary>
public sealed class JoinedPhone : Entity, IRestaurantOwned
{
    /// <summary>The longest display name a Guest may pick.</summary>
    public const int MaxNameLength = 30;

    public Guid RestaurantId { get; set; }

    public Guid TableId { get; set; }

    /// <summary>The Table's visit it joined; a later visit, after the Order closed, needs the new Table Code.</summary>
    public Guid VisitId { get; set; }

    public required string DeviceToken { get; set; }

    /// <summary>The display name its Guest picked, so the others at the Table know which picks are theirs.</summary>
    public required string Name { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    /// <summary>
    /// The phone's Cart as it last published it, for the rest of the Table to see. The Cart itself lives on the
    /// phone, and only this phone changes it; sending a Round empties it.
    /// </summary>
    public List<CartLine> Cart { get; set; } = [];

    /// <summary>
    /// When Staff removed it from the Order, for a reason, such as a stranger's phone: it can't order to the Table
    /// or rejoin this visit.
    /// </summary>
    public DateTimeOffset? RemovedAt { get; set; }

    public string? RemoveReason { get; set; }

    public Guid? RemovedByStaffId { get; set; }

    public string? RemovedByName { get; set; }
}

/// <summary>A Cart line: a Menu Item with the Options picked for it, a quantity and an optional note.</summary>
public sealed record CartLine
{
    public Guid MenuItemId { get; set; }

    public int Quantity { get; set; }

    public List<Guid> OptionIds { get; set; } = [];

    public string? Note { get; set; }
}
