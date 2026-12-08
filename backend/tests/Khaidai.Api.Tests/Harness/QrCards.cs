using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace Khaidai.Api.Tests.Harness;

/// <summary>One printed QR card, as a person reads it off the page.</summary>
/// <param name="ShortUrl">The short URL printed under the QR code.</param>
/// <param name="HasQrCode">Whether the card carries an image: its QR code.</param>
public sealed record QrCard(string Text, string ShortUrl, bool HasQrCode);

/// <summary>Reads the QR cards PDF the server makes: one card per page.</summary>
public static partial class QrCards
{
    public static IReadOnlyList<QrCard> Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);

        return document.GetPages()
            .Select(page =>
            {
                var text = string.Join(" ", page.GetWords().Select(w => w.Text));

                return new QrCard(
                    text,
                    ShortUrl().Match(text).Value,
                    page.GetImages().Any());
            })
            .ToList();
    }

    [GeneratedRegex(@"https?://\S+/t/\S+")]
    private static partial Regex ShortUrl();
}
