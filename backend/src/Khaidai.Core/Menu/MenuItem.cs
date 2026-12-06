using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

public sealed class MenuItem : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public required string NameEn { get; set; }

    public string? NameBn { get; set; }

    /// <summary>Entered in whole taka; stored in poisha like all money.</summary>
    public long PricePoisha { get; set; }

    public int Position { get; set; }
}
