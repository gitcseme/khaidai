using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

/// <summary>A Guest phone's own device token, as the Guest app mirrors it in local storage.</summary>
public static class GuestPhoneToken
{
    public sealed record DeviceTokenDto(string Token);

    public static async Task<string> DeviceToken(this GuestPhone phone) =>
        (await phone.Http.GetFromJsonAsync<DeviceTokenDto>("/api/device"))!.Token;

    /// <summary>
    /// The same phone after a refresh in which the browser lost its cookie: the Guest app sends the token it
    /// mirrored instead.
    /// </summary>
    public static GuestPhone SamePhoneWithoutCookies(this KhaidaiApp app, string deviceToken)
    {
        var phone = app.NewGuestPhone();
        phone.Http.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);

        return phone;
    }
}
