namespace Khaidai.Core.Tenancy;

/// <summary>A tenant of the platform: one dine-in location.</summary>
public sealed class Restaurant
{
    public Guid Id { get; set; }
    public required string NameEn { get; set; }
    public string? NameBn { get; set; }
    public required string Slug { get; set; }
}
