namespace Khaidai.Core.Tenancy;

/// <summary>A business that subscribes to Khaidai: one tenant of the platform (one location in the MVP).</summary>
public sealed class Restaurant
{
    public Guid Id { get; set; }
    public required string NameEn { get; set; }
    public string? NameBn { get; set; }
    public required string Slug { get; set; }
}
