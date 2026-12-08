using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>One submission of picks to the kitchen. Its id comes from the phone, so a retry can't duplicate it.</summary>
public sealed class Round : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid OrderId { get; set; }

    public required string DeviceToken { get; set; }

    /// <summary>The display name of the Guest who sent it, as it was when it arrived.</summary>
    public string? GuestName { get; set; }

    public DateTimeOffset SentAt { get; set; }

    public List<RoundLine> Lines { get; set; } = [];
}

/// <summary>
/// A sent line. Its name, unit price (the Menu Item's plus its Options'), Options and note are frozen when the
/// Round arrives; later Menu edits never change them.
/// </summary>
public sealed class RoundLine : Entity, IRestaurantOwned
{
    public const int MaxNoteLength = 100;

    public Guid RestaurantId { get; set; }

    public Guid RoundId { get; set; }

    public int Position { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>Missing when the Menu Item had no English name.</summary>
    public string? NameEn { get; set; }

    public string? NameBn { get; set; }

    /// <summary>The frozen name in both languages, read like any other Menu text.</summary>
    public Bilingual Name => new(NameEn, NameBn);

    /// <summary>The Menu Item's price with what its Options added, when the Round arrived.</summary>
    public long UnitPricePoisha { get; set; }

    public int Quantity { get; set; }

    /// <summary>The Guest's note for the Kitchen, such as "less oil"; null when there is none.</summary>
    public string? Note { get; set; }

    /// <summary>The Options picked, in Menu order, as they were when the Round arrived.</summary>
    public List<RoundLineOption> Options { get; set; } = [];
}

/// <summary>An Option picked on a sent line, frozen: removing or renaming the Option later changes nothing here.</summary>
public sealed class RoundLineOption : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid RoundLineId { get; set; }

    public int Position { get; set; }

    /// <summary>The Option it was; not a reference, as the Option may be gone.</summary>
    public Guid OptionId { get; set; }

    public string? NameEn { get; set; }

    public string? NameBn { get; set; }

    public Bilingual Name => new(NameEn, NameBn);

    public long PriceAdditionPoisha { get; set; }
}
