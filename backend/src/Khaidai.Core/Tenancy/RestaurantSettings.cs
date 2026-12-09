using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <param name="EscalationMinutes">How long a Round may wait for the Kitchen before Managers are told.</param>
/// <param name="IdleLimitHours">How long an Order may go without a new Round before it is flagged Idle.</param>
public sealed record TimeLimits(int EscalationMinutes, int IdleLimitHours);

/// <summary>
/// The settings a Manager or Owner changes for their Restaurant: so far, the escalation time and the idle limit. The
/// unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class RestaurantSettings(KhaidaiDb db)
{
    public const int MinEscalationMinutes = 1;
    public const int MaxEscalationMinutes = 30;
    public const int MinIdleLimitHours = 1;
    public const int MaxIdleLimitHours = 24;

    private static readonly Refusal BadEscalation = Refusal.Invalid(
        $"The escalation time is {MinEscalationMinutes} to {MaxEscalationMinutes} minutes.");

    private static readonly Refusal BadIdleLimit = Refusal.Invalid(
        $"The idle limit is {MinIdleLimitHours} to {MaxIdleLimitHours} hours.");

    public async Task<TimeLimits> Get() => Of(await Restaurant());

    public async Task<Outcome<TimeLimits>> Change(TimeLimits settings)
    {
        if (settings.EscalationMinutes is < MinEscalationMinutes or > MaxEscalationMinutes)
        {
            return BadEscalation;
        }

        if (settings.IdleLimitHours is < MinIdleLimitHours or > MaxIdleLimitHours)
        {
            return BadIdleLimit;
        }

        var restaurant = await Restaurant();
        restaurant.EscalationTime = TimeSpan.FromMinutes(settings.EscalationMinutes);
        restaurant.IdleLimit = TimeSpan.FromHours(settings.IdleLimitHours);
        await db.SaveChangesAsync();

        return Of(restaurant);
    }

    private Task<Restaurant> Restaurant() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);

    private static TimeLimits Of(Restaurant restaurant) =>
        new((int)restaurant.EscalationTime.TotalMinutes, (int)restaurant.IdleLimit.TotalHours);
}
