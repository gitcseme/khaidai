using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>
/// A named question a Guest answers about a Menu Item, such as Portion, Spice or Extras: pick one or pick several,
/// required or optional. Option Groups are flat: an Option never opens another group.
/// </summary>
public sealed class OptionGroup : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>In at least one language.</summary>
    public required Bilingual Name { get; set; }

    /// <summary>Pick several Options, up to <see cref="MaxPicks"/>; otherwise pick one.</summary>
    public bool PickSeveral { get; set; }

    /// <summary>A Guest can't add the Menu Item without picking here.</summary>
    public bool Required { get; set; }

    /// <summary>Pick-several only: at most this many Options; null when there is no maximum.</summary>
    public int? MaxPicks { get; set; }

    /// <summary>Where it comes among the Menu Item's Option Groups.</summary>
    public int Position { get; set; }

    public List<Option> Options { get; set; } = [];

    /// <summary>The most Options a Guest may pick here.</summary>
    public int MostPicks => PickSeveral ? MaxPicks ?? Options.Count : 1;
}

/// <summary>One answer within an Option Group, such as Full or Extra egg, which may add to the Menu Item's price.</summary>
public sealed class Option : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid OptionGroupId { get; set; }

    /// <summary>In at least one language.</summary>
    public required Bilingual Name { get; set; }

    /// <summary>Added to the Menu Item's price when picked; entered in whole taka, stored in poisha.</summary>
    public long PriceAdditionPoisha { get; set; }

    /// <summary>When picked, how many people the Menu Item serves instead; null to leave its serves-N.</summary>
    public int? ServesMin { get; set; }

    public int? ServesMax { get; set; }

    /// <summary>Where it comes within its Option Group.</summary>
    public int Position { get; set; }
}
