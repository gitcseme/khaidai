using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;

namespace Khaidai.Core.Billing;

/// <summary>One item on the Bill: a sent line not Voided, at its frozen unit price.</summary>
public sealed record BillLine(Bilingual Name, IReadOnlyList<Bilingual> Options, int Quantity, long UnitPricePoisha)
{
    public long TotalPoisha => UnitPricePoisha * Quantity;
}

/// <summary>
/// What a Table owes, in integer poisha, worked out by the Restaurant's <see cref="BillRules"/>:
/// <list type="bullet">
/// <item>the subtotal of every item not Voided;</item>
/// <item>the service charge, the Restaurant's percentage of the subtotal, as its own line;</item>
/// <item>VAT on subtotal plus service charge at the Restaurant's rate, added to it, or, when prices include VAT,
/// extracted from it as gross × R / (100 + R);</item>
/// <item>a rounding line, 0 or below, that takes the total down to whole taka.</item>
/// </list>
/// A fraction of a poisha, in the service charge or VAT, rounds half up.
/// </summary>
public sealed record Bill(
    IReadOnlyList<BillLine> Lines,
    BillRules Rules,
    long SubtotalPoisha,
    long ServiceChargePoisha,
    long VatPoisha,
    long RoundingPoisha,
    long TotalPoisha)
{
    private const long PoishaPerTaka = 100;

    /// <summary>The Bill of these Rounds, oldest first: Voided Rounds and Voided items count toward nothing.</summary>
    public static Bill Of(IEnumerable<Round> rounds, BillRules rules)
    {
        var lines = rounds
            .Where(r => r.Status != RoundStatus.Voided)
            .SelectMany(r => r.Lines.OrderBy(l => l.Position))
            .Where(l => !l.Voided)
            .Select(l => new BillLine(
                l.Name,
                l.Options.OrderBy(o => o.Position).Select(o => o.Name).ToList(),
                l.Quantity,
                l.UnitPricePoisha))
            .ToList();

        var subtotal = lines.Sum(l => l.TotalPoisha);
        var serviceCharge = HalfUp(subtotal * (decimal)rules.ServiceChargePercent / 100);
        var vatBase = subtotal + serviceCharge;

        var vat = HalfUp(rules.PricesIncludeVat
            ? vatBase * (decimal)rules.VatPercent / (100 + rules.VatPercent)
            : vatBase * (decimal)rules.VatPercent / 100);
        var beforeRounding = rules.PricesIncludeVat ? vatBase : vatBase + vat;

        var total = beforeRounding / PoishaPerTaka * PoishaPerTaka;

        return new Bill(lines, rules, subtotal, serviceCharge, vat, total - beforeRounding, total);
    }

    private static long HalfUp(decimal poisha) => (long)Math.Round(poisha, MidpointRounding.AwayFromZero);
}
