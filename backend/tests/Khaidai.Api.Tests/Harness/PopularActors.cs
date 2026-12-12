namespace Khaidai.Api.Tests.Harness;

// ---- Popular: what other Tables really order, as Guests see it on the Menu ----

public static class PopularWork
{
    /// <summary>
    /// <paramref name="count"/> Orders at the Table, one after another, each a Round Staff send for the Guests and
    /// then pay in full at the counter.
    /// </summary>
    public static async Task PaidOrders(this StaffDevice device, Guid tableId, int count, params LineRequest[] lines)
    {
        for (var i = 0; i < count; i++)
        {
            await device.Ordered(tableId, lines);
            await device.PaidInFull(tableId);
        }
    }

    /// <summary>The Table's open Order, paid in cash for all it still owes.</summary>
    public static async Task PaidInFull(this StaffDevice device, Guid tableId)
    {
        var bill = await device.StaffBill(tableId);
        await device.RecordPayment(tableId, new PaymentRequest("Cash", bill.OwedPoisha)).Recorded();
    }

    /// <summary>The names of the Menu Items a Guest at the Table sees marked Popular, in Menu order.</summary>
    public static async Task<IReadOnlyList<string>> PopularAt(this GuestPhone phone, string tableKey) =>
        (await phone.Menu(tableKey)).Items.Where(i => i.Popular).Select(i => i.Name.En!).ToList();
}
