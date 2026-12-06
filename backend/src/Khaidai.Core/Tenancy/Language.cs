namespace Khaidai.Core.Tenancy;

/// <summary>The languages of Khaidai: Guests read the Menu in either.</summary>
public enum Language
{
    En,
    Bn,
}

/// <summary>How a language is spelled to the apps and named to people.</summary>
public static class Languages
{
    /// <summary>What to say when a language code isn't one of ours.</summary>
    public const string Expected = "The default language is \"bn\" (Bangla) or \"en\" (English).";

    /// <summary>How the API spells a language: "en" or "bn".</summary>
    public static string Code(this Language language) => language switch
    {
        Language.En => "en",
        Language.Bn => "bn",
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, null),
    };

    /// <summary>The language this code spells, or null when it spells none.</summary>
    public static Language? Parse(string? code) =>
        Enum.GetValues<Language>().Select(l => (Language?)l).FirstOrDefault(l => l!.Value.Code() == code);

    /// <summary>Its name in a sentence: "English" or "Bangla".</summary>
    public static string Name(this Language language) => language switch
    {
        Language.En => "English",
        Language.Bn => "Bangla",
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, null),
    };
}
