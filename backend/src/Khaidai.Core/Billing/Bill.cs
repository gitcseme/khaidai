using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;

namespace Khaidai.Core.Billing;

/// <summary>
/// One item on the Bill: a sent line not Voided, at its frozen unit price. Its VAT is also worked out the way the
/// official VAT form lists it per line: the unit price before VAT, the line's VAT, and its total with VAT.
/// </summary>
public sealed record BillLine(
    Bilingual Name,
    IReadOnlyList<Bilingual> Options,
    int Quantity,
    long UnitPricePoisha,
    long UnitPriceBeforeVatPoisha,
    long VatPoisha,
    long TotalWithVatPoisha)
{
    public long TotalPoisha => UnitPricePoisha * Quantity;

    /// <summary>A line at its frozen unit price, its VAT added to it or extracted from it by <paramref name="rules"/>.</summary>
    public static BillLine Of(
        Bilingual name,
        IReadOnlyList<Bilingual> options,
        int quantity,
        long unitPricePoisha,
        BillRules rules)
    {
        var total = unitPricePoisha * quantity;
        if (rules.PricesIncludeVat)
        {
            return new BillLine(
                name,
                options,
                quantity,
                unitPricePoisha,
                Bill.HalfUp(unitPricePoisha * 100m / (100 + rules.VatPercent)),
                Bill.HalfUp(total * (decimal)rules.VatPercent / (100 + rules.VatPercent)),
                total);
        }

        var vat = Bill.HalfUp(total * (decimal)rules.VatPercent / 100);

        return new BillLine(name, options, quantity, unitPricePoisha, unitPricePoisha, vat, total + vat);
    }
}

/// <summary>
/// What a Table owes, in integer poisha, worked out by the Restaurant's <see cref="BillRules"/>:
/// <list type="bullet">
/// <item>the subtotal of every item not Voided;</item>
/// <item>the Discount a Manager applied, if any, off the subtotal;</item>
/// <item>the service charge, the Restaurant's percentage of the subtotal less the Discount, as its own line;</item>
/// <item>VAT on that plus the service charge at the Restaurant's rate, added to it, or, when prices include VAT,
/// extracted from it as gross × R / (100 + R);</item>
/// <item>a rounding line, 0 or below, that takes the total down to whole taka.</item>
/// </list>
/// A fraction of a poisha, in the Discount, the service charge or VAT, rounds half up.
/// </summary>
public sealed record Bill(
    IReadOnlyList<BillLine> Lines,
    BillRules Rules,
    long SubtotalPoisha,
    BillDiscount? Discount,
    long DiscountPoisha,
    long ServiceChargePoisha,
    long VatPoisha,
    long RoundingPoisha,
    long TotalPoisha)
{
    private const long PoishaPerTaka = 100;

    /// <summary>
    /// The Bill of these Rounds, oldest first, less <paramref name="discount"/>: Voided Rounds and Voided items count
    /// toward nothing.
    /// </summary>
    public static Bill Of(IEnumerable<Round> rounds, BillRules rules, BillDiscount? discount = null) =>
        OfLines(
            rounds
                .Where(r => r.Status != RoundStatus.Voided)
                .SelectMany(r => r.Lines.OrderBy(l => l.Position))
                .Where(l => !l.Voided)
                .Select(l => BillLine.Of(
                    l.Name,
                    l.Options.OrderBy(o => o.Position).Select(o => o.Name).ToList(),
                    l.Quantity,
                    l.UnitPricePoisha,
                    rules))
                .ToList(),
            rules,
            discount);

    /// <summary>The Bill of these lines, each made by <see cref="BillLine.Of"/> under the same rules, less <paramref name="discount"/>.</summary>
    public static Bill OfLines(IReadOnlyList<BillLine> lines, BillRules rules, BillDiscount? discount = null)
    {
        var subtotal = lines.Sum(l => l.TotalPoisha);
        var discounted = discount?.Of(subtotal) ?? 0;
        var serviceCharge = HalfUp((subtotal - discounted) * (decimal)rules.ServiceChargePercent / 100);
        var vatBase = subtotal - discounted + serviceCharge;

        var vat = HalfUp(rules.PricesIncludeVat
            ? vatBase * (decimal)rules.VatPercent / (100 + rules.VatPercent)
            : vatBase * (decimal)rules.VatPercent / 100);
        var beforeRounding = rules.PricesIncludeVat ? vatBase : vatBase + vat;

        var total = beforeRounding / PoishaPerTaka * PoishaPerTaka;

        return new Bill(
            lines,
            rules,
            subtotal,
            discount,
            discounted,
            serviceCharge,
            vat,
            total - beforeRounding,
            total);
    }

    /// <summary>Poisha, a fraction of one rounded half up.</summary>
    internal static long HalfUp(decimal poisha) => (long)Math.Round(poisha, MidpointRounding.AwayFromZero);
}
