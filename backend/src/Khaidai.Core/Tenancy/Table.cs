namespace Khaidai.Core.Tenancy;

public sealed class Table
{
    public Guid Id { get; set; }
    public Guid RestaurantId { get; set; }
    public required string Label { get; set; }

    /// <summary>The short, permanent key in the Table's URL (what its QR code encodes).</summary>
    public required string Key { get; set; }
}
