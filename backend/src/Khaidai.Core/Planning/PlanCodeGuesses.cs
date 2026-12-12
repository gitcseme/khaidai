using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Planning;

/// <summary>
/// One phone's wrong Plan Codes at one Restaurant's Tables, limited like the Table Code: 5 in a row, and it waits
/// 5 minutes before it may try again. A Plan link can't be guessed, so it isn't limited.
/// </summary>
public sealed class PlanCodeGuesses : Entity, IRestaurantOwned
{
    public static readonly LockoutRule Rule = new(WrongTriesPerLockout: 5, LockoutTime: TimeSpan.FromMinutes(5));

    public Guid RestaurantId { get; set; }

    public required string DeviceToken { get; set; }

    public Lockout Lockout { get; set; } = new();
}
