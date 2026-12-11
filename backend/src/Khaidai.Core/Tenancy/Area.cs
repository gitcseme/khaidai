namespace Khaidai.Core.Tenancy;

/// <summary>
/// The part of a city a Restaurant is in, such as Dhaka › Dhanmondi: one entry of the fixed list Khaidai Admin
/// keeps, which Restaurants pick from and Guests filter the finder by. Shared by every Restaurant, so not
/// Restaurant-owned.
/// </summary>
public sealed class Area : Entity
{
    public const int MaxNameLength = 60;

    public required string CityEn { get; set; }

    public required string CityBn { get; set; }

    public required string NameEn { get; set; }

    public required string NameBn { get; set; }
}
