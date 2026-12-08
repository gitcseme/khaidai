using Khaidai.Core.Tenancy;
using QRCoder;
using QuestPDF;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Khaidai.Api.Modules;

/// <summary>
/// The QR cards a Manager prints once and puts on the Tables: one A6 card per page, with the Restaurant's name,
/// the Table's label, its QR code and the short URL it encodes, and "Ask Staff for your Table Code" in Bangla and
/// English. Never the Table Code itself: it changes every visit, and the card is permanent.
/// </summary>
public static class QrCardsPdf
{
    /// <summary>Lato (bundled with QuestPDF) for Latin text, then Noto Sans Bengali for Bangla.</summary>
    private static readonly string[] Fonts = ["Lato", "Noto Sans Bengali"];

    private static readonly Lazy<bool> Ready = new(() =>
    {
        // Khaidai qualifies for QuestPDF's Community License; see the PR that added it.
        Settings.License = LicenseType.Community;

        foreach (var font in new[] { "NotoSansBengali-Regular.ttf", "NotoSansBengali-Bold.ttf" })
        {
            using var stream = typeof(QrCardsPdf).Assembly.GetManifestResourceStream($"Khaidai.Api.Fonts.{font}")
                ?? throw new InvalidOperationException($"The font {font} isn't embedded in the API.");
            FontManager.RegisterFontFromStream(stream);
        }

        return true;
    });

    /// <param name="shortUrl">The short URL of a Table, which its QR code encodes.</param>
    public static byte[] Make(Restaurant restaurant, IReadOnlyList<Table> tables, Func<Table, string> shortUrl)
    {
        _ = Ready.Value;

        return Document
            .Create(document =>
            {
                foreach (var table in tables)
                {
                    document.Page(page => Card(page, restaurant, table, shortUrl(table)));
                }
            })
            .GeneratePdf();
    }

    private static void Card(PageDescriptor page, Restaurant restaurant, Table table, string shortUrl)
    {
        page.Size(PageSizes.A6);
        page.Margin(8, Unit.Millimetre);
        page.DefaultTextStyle(text => text.FontFamily(Fonts).FontSize(11).FontColor(Colors.Grey.Darken4));

        page.Content().AlignCenter().Column(card =>
        {
            card.Spacing(3, Unit.Millimetre);

            card.Item().AlignCenter().Text(restaurant.NameEn).FontSize(18).Bold();
            card.Item().AlignCenter().Text(restaurant.NameBn).FontSize(14);
            card.Item().AlignCenter().Text($"Table {table.Label}").FontSize(22).Bold();
            card.Item().AlignCenter().Width(60, Unit.Millimetre).Image(QrCode(shortUrl));
            card.Item().AlignCenter().Text(shortUrl).FontSize(10);
            card.Item().AlignCenter().Text("Ask Staff for your Table Code").FontSize(12).Bold();
            card.Item().AlignCenter().Text("টেবিল কোডের জন্য স্টাফকে জিজ্ঞাসা করুন").FontSize(12).Bold();
        });
    }

    /// <summary>The QR code of a URL as a PNG, with enough error correction to survive a stained card.</summary>
    private static byte[] QrCode(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);

        return new PngByteQRCode(data).GetGraphic(pixelsPerModule: 20);
    }
}
