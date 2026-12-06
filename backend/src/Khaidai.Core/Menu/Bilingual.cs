using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>
/// A text of the Menu in English and Bangla. Either may be missing; Guests then read the other one.
/// </summary>
public sealed record Bilingual(string? En, string? Bn)
{
    public static readonly Bilingual None = new(null, null);

    public bool IsEmpty => En is null && Bn is null;

    /// <summary>How the Menu editor and the Kitchen show it in a sentence: the English text, else the Bangla.</summary>
    public string Display => In(Language.En);

    /// <summary>The text in this language, else in the other one, else nothing.</summary>
    public string In(Language language) =>
        (language == Language.Bn ? Bn ?? En : En ?? Bn) ?? "";

    /// <summary>As entered, trimmed, with a blank language counted as missing.</summary>
    public static Bilingual Entered(string? en, string? bn) => new(Clean(en), Clean(bn));

    public bool Fits(int maxLength) => (En?.Length ?? 0) <= maxLength && (Bn?.Length ?? 0) <= maxLength;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
