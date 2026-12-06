using System.Text.RegularExpressions;

namespace Khaidai.Core.Tenancy;

/// <summary>A business that subscribes to Khaidai: one tenant of the platform (one location in the MVP).</summary>
public sealed partial class Restaurant : Entity
{
    public required string NameEn { get; set; }

    public required string NameBn { get; set; }

    /// <summary>In the public link khaidai.app/r/&lt;slug&gt;; only Khaidai Admin sets it.</summary>
    public required string Slug { get; set; }

    /// <summary>The language Guests first see the Menu in; they can switch to the other.</summary>
    public Language DefaultLanguage { get; set; } = Language.En;

    /// <summary>Lowercase letters and digits joined by single hyphens, 3 to 40 characters: "star-kabab-2".</summary>
    public static bool IsWellFormedSlug(string slug) => slug.Length is >= 3 and <= 40 && SlugPattern().IsMatch(slug);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}
