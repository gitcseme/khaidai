using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Manager generates a new Table Code mid-visit when the code leaks: the old code stops joining, and the phones
/// already at the Table stay joined to its Order.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class NewTableCodeTests(KhaidaiApp app)
{
    [Fact]
    public async Task The_old_code_stops_joining_and_the_seated_phones_stay()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        var oldCode = await app.TableCode(star);
        await using var tablesScreen = await manager.OpenBillRequestsScreen(app);

        var response = await manager.NewTableCode(tableId);

        response.EnsureSuccessStatusCode();
        Assert.Equal("staff.tables", await tablesScreen.NextHint());
        var table = (await response.Content.ReadFromJsonAsync<TableDto>())!;
        Assert.NotEqual(oldCode, table.Code);
        Assert.Equal(table.Code, await app.TableCode(star));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await app.NewGuestPhone().EnterTableCode(star.TableKey, oldCode, "Stranger")).StatusCode);
        Assert.True(await asha.IsJoined(star.TableKey));
        Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        (await app.NewGuestPhone().EnterTableCode(star.TableKey, table.Code, "Rafi")).EnsureSuccessStatusCode();
    }

    [Theory]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Kitchen)]
    public async Task Only_Managers_and_Owners_change_a_Table_Code(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var other = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.NewTableCode(await other.TableId(star))).StatusCode);
    }
}
