using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class GuestDeviceTokenTests(KhaidaiApp app)
{
    private sealed record DeviceView(string Token);

    [Fact]
    public async Task A_phone_gets_an_anonymous_128_bit_device_token_in_an_httpOnly_cookie_on_its_first_visit()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 420));
        var http = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var response = await http.GetAsync($"/api/tables/{star.TableKey}/menu");

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("kd_device="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);

        var token = cookie["kd_device=".Length..cookie.IndexOf(';')];
        var tokenBytes = Convert.FromBase64String(token.Replace('-', '+').Replace('_', '/') + "==");
        Assert.Equal(16, tokenBytes.Length);
    }

    [Fact]
    public async Task A_phone_keeps_the_same_device_token_and_can_read_it_to_mirror_it()
    {
        var phone = app.NewGuestPhone();

        var first = await phone.Http.GetFromJsonAsync<DeviceView>("/api/device");
        var second = await phone.Http.GetFromJsonAsync<DeviceView>("/api/device");

        Assert.Equal(first!.Token, second!.Token);
    }

    [Fact]
    public async Task A_phone_that_lost_its_cookie_gets_its_mirrored_token_back()
    {
        var mirrored = (await app.NewGuestPhone().Http.GetFromJsonAsync<DeviceView>("/api/device"))!.Token;

        var phoneWithoutCookie = app.NewGuestPhone();
        phoneWithoutCookie.Http.DefaultRequestHeaders.Add("X-Device-Token", mirrored);

        var restored = await phoneWithoutCookie.Http.GetFromJsonAsync<DeviceView>("/api/device");

        Assert.Equal(mirrored, restored!.Token);
    }
}
