using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// One phone's wrong Table Codes at one Restaurant: 5 in a row, and it waits 5 minutes before it may try again.
/// </summary>
public sealed class TableCodeGuesses : Entity, IRestaurantOwned
{
    public static readonly LockoutRule Rule = new(WrongTriesPerLockout: 5, LockoutTime: TimeSpan.FromMinutes(5));

    public Guid RestaurantId { get; set; }

    public required string DeviceToken { get; set; }

    public Lockout Lockout { get; set; } = new();
}
