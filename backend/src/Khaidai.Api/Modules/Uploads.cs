using Khaidai.Core.Media;

namespace Khaidai.Api.Modules;

/// <summary>Photos and videos as the apps upload them: the whole request body, typed by its Content-Type.</summary>
public static class Uploads
{
    /// <summary>A photo's bytes, read no further than one past <see cref="PhotoUploads.MaxBytes"/>.</summary>
    public static Task<byte[]> ReadPhoto(this HttpRequest request) => request.ReadUpload(PhotoUploads.MaxBytes);

    /// <summary>
    /// The upload's bytes, read no further than one past the most it may have, so an oversized upload is refused by
    /// its rule (such as <see cref="PhotoUploads.MaxBytes"/>) without being read in full.
    /// </summary>
    public static async Task<byte[]> ReadUpload(this HttpRequest request, int maxBytes)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while (bytes.Length <= maxBytes
               && (read = await request.Body.ReadAsync(buffer, request.HttpContext.RequestAborted)) > 0)
        {
            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }
}
