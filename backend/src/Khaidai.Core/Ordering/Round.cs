using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>One submission of picks to the kitchen. Its id comes from the phone, so a retry can't duplicate it.</summary>
public sealed class Round : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid OrderId { get; set; }

    public required string DeviceToken { get; set; }

    public DateTimeOffset SentAt { get; set; }

    public List<RoundLine> Lines { get; set; } = [];
}

/// <summary>A sent line. Name and price are frozen when the Round arrives; later Menu edits never change them.</summary>
public sealed class RoundLine : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid RoundId { get; set; }

    public int Position { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>Missing when the Menu Item had no English name.</summary>
    public string? NameEn { get; set; }

    public string? NameBn { get; set; }

    /// <summary>The frozen name in both languages, read like any other Menu text.</summary>
    public Bilingual Name => new(NameEn, NameBn);

    public long UnitPricePoisha { get; set; }

    public int Quantity { get; set; }
}
