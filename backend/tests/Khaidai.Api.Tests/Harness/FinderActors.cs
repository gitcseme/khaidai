using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Restaurant finder, as the Guest app and the Settings screen see it ----

/// <param name="Slug">Opens its public page, khaidai.app/r/&lt;slug&gt;.</param>
/// <param name="Area">The Area it is in; null until its Manager picks one.</param>
/// <param name="LogoUrl">Its logo, square; null for none.</param>
/// <param name="TopPopularMenuItem">Its most ordered Popular Menu Item; null while none is Popular.</param>
public sealed record FinderResultDto(
    string Slug,
    Bilingual Name,
    AreaDto? Area,
    string? LogoUrl,
    Bilingual? TopPopularMenuItem);

public sealed record FinderListingRequest(bool Listed);

public sealed record FinderListingDto(bool Listed);

public static class FinderScreens
{
    public const string FinderPath = "/api/finder";

    public const string ListingPath = "/api/staff/finder-listing";

    /// <summary>A Guest at home searches the finder by name, in one Area or in all of them.</summary>
    public static async Task<IReadOnlyList<FinderResultDto>> Find(this GuestPhone phone, string? name = null, Guid? areaId = null)
    {
        var query = new List<string>();
        if (name is not null)
        {
            query.Add($"q={Uri.EscapeDataString(name)}");
        }

        if (areaId is not null)
        {
            query.Add($"areaId={areaId}");
        }

        var url = query.Count == 0 ? FinderPath : $"{FinderPath}?{string.Join('&', query)}";

        return (await phone.Http.GetFromJsonAsync<List<FinderResultDto>>(url))!;
    }

    /// <summary>An Owner or Manager switches "listed in finder" on the Settings screen.</summary>
    public static Task<HttpResponseMessage> ListInFinder(this StaffDevice device, bool listed) =>
        device.Http.PutAsJsonAsync(ListingPath, new FinderListingRequest(listed));
}
