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

/// <summary>How a Restaurant's Bills are worked out, and the BIN its paid Bills carry (null until set).</summary>
public sealed record BillSetup(BillRules Rules, string? Bin)
{
    public static BillSetup Of(Restaurant restaurant) => new(BillRules.Of(restaurant), restaurant.Bin);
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

    private static readonly Refusal BadBin = Refusal.Invalid("The Restaurant's BIN is 9 or 13 digits.");

    public async Task<BillSetup> Get() => BillSetup.Of(await Restaurant());

    public async Task<Outcome<BillSetup>> Change(BillSetup setup)
    {
        var rules = setup.Rules;
        if (!VatRates.Contains(rules.VatPercent))
        {
            return BadVat;
        }

        if (rules.ServiceChargePercent is < 0 or > MaxServiceChargePercent)
        {
            return BadServiceCharge;
        }

        var bin = string.IsNullOrWhiteSpace(setup.Bin) ? null : setup.Bin.Trim();
        if (bin is not null && !BillPayments.IsWellFormedBin(bin))
        {
            return BadBin;
        }

        var restaurant = await Restaurant();
        restaurant.VatPercent = rules.VatPercent;
        restaurant.PricesIncludeVat = rules.PricesIncludeVat;
        restaurant.ServiceChargePercent = rules.ServiceChargePercent;
        restaurant.Bin = bin;
        await db.SaveChangesAsync();

        return BillSetup.Of(restaurant);
    }

    private Task<Restaurant> Restaurant() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
}
