using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>A named grouping of Menu Items within a Menu, such as starters or drinks.</summary>
public sealed class Category : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public required Bilingual Name { get; set; }

    /// <summary>Where it comes in the Menu; the Menu editor orders Categories by dragging.</summary>
    public int Position { get; set; }
}
