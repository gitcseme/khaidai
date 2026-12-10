using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// When a phone, on one network, last sent a Round to a Restaurant: a phone sends at most 1 Round every 30 seconds.
/// The limit is keyed on the device token together with the IP address it came from.
/// </summary>
public sealed class LastRoundFromPhone : Entity, IRestaurantOwned
{
    /// <summary>The shortest time between two Rounds from one phone.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    /// <summary>The limit's name in a refusal, so the Guest app says it in the Guest's own words.</summary>
    public const string LimitName = "RoundsPerPhone";

    /// <summary>The longest IP address as text: an IPv6 address with a zone, with room to spare.</summary>
    public const int MaxIpAddressLength = 64;

    public Guid RestaurantId { get; set; }

    public required string DeviceToken { get; set; }

    /// <summary>The address the Round came from; empty when the request didn't say.</summary>
    public required string IpAddress { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>
    /// Refuses a Round sent before the wait since the last one is over; otherwise counts this one as sent
    /// <paramref name="now"/>.
    /// </summary>
    public Refusal? Send(DateTimeOffset now)
    {
        if (SentAt is { } last && now - last < Wait)
        {
            var seconds = (int)Math.Ceiling((Wait - (now - last)).TotalSeconds);

            return Refusal.TooSoon(
                $"You just sent a Round. Wait {seconds} seconds before sending another.",
                seconds,
                LimitName);
        }

        SentAt = now;

        return null;
    }
}
