namespace Khaidai.Core.Media;

/// <summary>
/// Where phones download stored media from: a CDN in production, the API itself in development and tests. A
/// stored key never changes what it holds, so its URL can be cached for good.
/// </summary>
public interface IMediaUrls
{
    string UrlOf(string key);
}

/// <summary>
/// URLs in the CDN's scheme, "{base}/media/{key}". With no base, they are relative ("/media/…"), and the apps pass
/// them through to the API, which serves the local media store.
/// </summary>
public sealed class CdnStyleMediaUrls(string baseUrl) : IMediaUrls
{
    public const string PathPrefix = "/media/";

    public string UrlOf(string key) => $"{baseUrl.TrimEnd('/')}{PathPrefix}{key}";
}
