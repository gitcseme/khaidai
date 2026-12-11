using Khaidai.Core.Media;
using Microsoft.Net.Http.Headers;

namespace Khaidai.Api.Modules;

/// <summary>
/// The CDN's stand-in until hosting is decided: serves the media store under "/media/{key}", the URLs
/// <see cref="CdnStyleMediaUrls"/> hands out. A key never changes what it holds, so phones may cache it for good.
/// </summary>
public static class MediaEndpoints
{
    public static void MapMedia(this IEndpointRouteBuilder app)
    {
        app.MapGet(CdnStyleMediaUrls.PathPrefix + "{**key}", async (string key, IMediaStore store, HttpContext http) =>
        {
            if (MediaKeys.ContentTypeOf(key) is not { } contentType || await store.Open(key) is not { } stored)
            {
                return Results.NotFound();
            }

            http.Response.Headers[HeaderNames.CacheControl] = "public, max-age=31536000, immutable";

            // Ranges let a phone start a video before it has all of it, and seek in it.
            return Results.Stream(stored, contentType, enableRangeProcessing: true);
        });
    }
}
