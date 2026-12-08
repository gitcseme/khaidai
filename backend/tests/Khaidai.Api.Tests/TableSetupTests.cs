using System.Net;
using System.Text.RegularExpressions;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>Managers set up their Restaurant's Tables once; every Role reads each Table's current Table Code.</summary>
[Collection(nameof(KhaidaiCollection))]
public sealed partial class TableSetupTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_adds_a_Table_by_label_and_it_gets_a_permanent_short_URL_and_a_Table_Code()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var added = await manager.AddedTable("Patio 2");

        Assert.Equal("Patio 2", added.Label);
        Assert.Matches(FourDigits(), added.Code);
        Assert.Equal($"https://khaidai.test/t/{added.Key}", added.ShortUrl);
        Assert.InRange(added.Key.Length, 5, 10);
        Assert.Contains(added, await manager.Tables());
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Every_Role_sees_the_current_Table_Code_of_every_Table(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var patio = await (await app.SignedInStaff(star, StaffRole.Manager)).AddedTable("Patio 2");
        var staff = await app.SignedInStaff(star, role);

        var tables = await staff.Tables();

        Assert.Equal(["7", "Patio 2"], tables.Select(t => t.Label));
        Assert.Equal(patio.Code, tables.Single(t => t.Label == "Patio 2").Code);
        Assert.All(tables, t => Assert.Matches(FourDigits(), t.Code));
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Only_Managers_and_Owners_add_and_delete_Tables(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var seven = Assert.Single(await (await app.SignedInStaff(star, StaffRole.Owner)).Tables());
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.AddTable("8")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.DeleteTable(seven.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.QrCardsResponse()).StatusCode);
        Assert.Equal(["7"], (await staff.Tables()).Select(t => t.Label));
    }

    [Fact]
    public async Task Two_Tables_in_use_never_share_a_label()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var again = await manager.AddTable(" 7 ");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("There is a Table 7 already.", await again.ProblemDetail());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await manager.AddTable("  ")).StatusCode);
    }

    [Fact]
    public async Task A_deleted_Tables_QR_code_says_the_table_no_longer_exists()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var seven = Assert.Single(await manager.Tables());

        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteTable(seven.Id)).StatusCode);

        var scanned = await app.NewGuestPhone().OpenTable(star.TableKey);
        Assert.Equal(HttpStatusCode.Gone, scanned.StatusCode);
        Assert.Equal("This table no longer exists.", await scanned.ProblemDetail());
        var joined = await app.NewGuestPhone().EnterTableCode(star.TableKey, seven.Code);
        Assert.Equal(HttpStatusCode.Gone, joined.StatusCode);
        Assert.Empty(await manager.Tables());

        // Its label is free again, for a new Table with a new QR code.
        var newSeven = await manager.AddedTable("7");
        Assert.NotEqual(seven.Key, newSeven.Key);
    }

    [Fact]
    public async Task A_Table_whose_Order_is_still_open_cant_be_deleted()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        (await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var seven = Assert.Single(await manager.Tables());

        var deleted = await manager.DeleteTable(seven.Id);

        Assert.Equal(HttpStatusCode.Conflict, deleted.StatusCode);
        Assert.Equal(["7"], (await manager.Tables()).Select(t => t.Label));
    }

    [Fact]
    public async Task The_QR_cards_PDF_has_a_card_for_every_Table_to_print()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await manager.AddedTable("Patio 2");
        var deleted = await manager.AddedTable("Old 9");
        await manager.DeleteTable(deleted.Id);
        var tables = await manager.Tables();

        var response = await manager.QrCardsResponse();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var cards = QrCards.Read(await response.Content.ReadAsByteArrayAsync());
        Assert.Collection(
            cards,
            seven => Assert.Contains("Table 7", seven.Text),
            patio => Assert.Contains("Table Patio 2", patio.Text));
        Assert.All(cards, card =>
        {
            Assert.Contains("Star Kabab", card.Text);
            Assert.Contains("Ask Staff for your Table Code", card.Text);
            Assert.True(card.HasQrCode);
        });
        Assert.Equal(tables.Select(t => t.ShortUrl), cards.Select(c => c.ShortUrl));
    }

    [GeneratedRegex("^[0-9]{4}$")]
    private static partial Regex FourDigits();
}
