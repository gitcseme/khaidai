namespace Khaidai.Core.Menu;

public sealed class MenuItem
{
    public Guid Id { get; set; }
    public Guid RestaurantId { get; set; }
    public required string NameEn { get; set; }
    public string? NameBn { get; set; }

    /// <summary>Entered in whole taka; stored in poisha like all money.</summary>
    public long PricePoisha { get; set; }

    public int Position { get; set; }
}
