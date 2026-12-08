using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A phone (its device token) that entered a Table's Table Code: it is joined to the Table for that visit, so it
/// stays joined through refreshes and dropped connections until the visit's Order closes.
/// </summary>
public sealed class JoinedPhone : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid TableId { get; set; }

    /// <summary>The Table's visit it joined; a later visit, after the Order closed, needs the new Table Code.</summary>
    public Guid VisitId { get; set; }

    public required string DeviceToken { get; set; }

    public DateTimeOffset JoinedAt { get; set; }
}
