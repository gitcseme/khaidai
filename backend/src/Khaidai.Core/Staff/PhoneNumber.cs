namespace Khaidai.Core.Staff;

/// <summary>A Bangladeshi phone number in one stored form, 01XXXXXXXXX, however it was typed.</summary>
public static class PhoneNumber
{
    private const string CountryCode = "880";

    /// <summary>Drops spaces, dashes and a leading +880 or 880, so "+880 1712-345678" is "01712345678".</summary>
    public static string Normalize(string typed)
    {
        var digits = new string(typed.Where(char.IsAsciiDigit).ToArray());

        return digits.StartsWith(CountryCode) ? "0" + digits[CountryCode.Length..] : digits;
    }
}
