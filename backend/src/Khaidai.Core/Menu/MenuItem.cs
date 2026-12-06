using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>One orderable dish or drink, in exactly one Category.</summary>
public sealed class MenuItem : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid CategoryId { get; set; }

    /// <summary>In at least one language.</summary>
    public required Bilingual Name { get; set; }

    public Bilingual ShortDescription { get; set; } = Bilingual.None;

    public Bilingual LongDescription { get; set; } = Bilingual.None;

    public Bilingual Ingredients { get; set; } = Bilingual.None;

    /// <summary>Entered in whole taka; stored in poisha like all money.</summary>
    public long PricePoisha { get; set; }

    /// <summary>How many people it serves: N when equal to <see cref="ServesMax"/>, else a range; null when unsaid.</summary>
    public int? ServesMin { get; set; }

    public int? ServesMax { get; set; }

    /// <summary>A draft, or taken off the Menu for now: Guests never see it, nor can they order it.</summary>
    public bool Hidden { get; set; }

    /// <summary>Where it comes within its Category; the Menu editor orders Menu Items by dragging.</summary>
    public int Position { get; set; }
}
