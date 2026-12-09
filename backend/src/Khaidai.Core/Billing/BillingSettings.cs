using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <param name="VatPercent">0 (none), 5 or 15.</param>
/// <param name="PricesIncludeVat">Menu prices include VAT: the Bill extracts it instead of adding it.</param>
/// <param name="ServiceChargePercent">0 to 20, of the subtotal.</param>
public sealed record BillRules(int VatPercent, bool PricesIncludeVat, int ServiceChargePercent)
{
    public static BillRules Of(Restaurant restaurant) =>
        new(restaurant.VatPercent, restaurant.PricesIncludeVat, restaurant.ServiceChargePercent);
}

/// <summary>
/// How a Manager or Owner has their Restaurant's Bills worked out. The unit of work is scoped to the Restaurant
/// already.
/// </summary>
public sealed class BillingSettings(KhaidaiDb db)
{
    /// <summary>The VAT rates a Restaurant may charge, in percent; 0 is none.</summary>
    public static readonly IReadOnlyList<int> VatRates = [0, 5, 15];

    public const int MaxServiceChargePercent = 20;

    private static readonly Refusal BadVat = Refusal.Invalid("The VAT rate is 5%, 15% or none.");

    private static readonly Refusal BadServiceCharge =
        Refusal.Invalid($"The service charge is 0% to {MaxServiceChargePercent}%.");

    public async Task<BillRules> Get() => BillRules.Of(await Restaurant());

    public async Task<Outcome<BillRules>> Change(BillRules rules)
    {
        if (!VatRates.Contains(rules.VatPercent))
        {
            return BadVat;
        }

        if (rules.ServiceChargePercent is < 0 or > MaxServiceChargePercent)
        {
            return BadServiceCharge;
        }

        var restaurant = await Restaurant();
        restaurant.VatPercent = rules.VatPercent;
        restaurant.PricesIncludeVat = rules.PricesIncludeVat;
        restaurant.ServiceChargePercent = rules.ServiceChargePercent;
        await db.SaveChangesAsync();

        return BillRules.Of(restaurant);
    }

    private Task<Restaurant> Restaurant() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
}
