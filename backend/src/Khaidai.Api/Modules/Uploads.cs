using Khaidai.Core.Media;

namespace Khaidai.Api.Modules;

/// <summary>Photos as the apps upload them: the whole request body, typed by its Content-Type.</summary>
public static class Uploads
{
    /// <summary>
    /// The upload's bytes, read no further than one past the most a photo may have, so an oversized upload is
    /// refused by the photo rule (<see cref="PhotoUploads.MaxBytes"/>) without being read in full.
    /// </summary>
    public static async Task<byte[]> ReadPhoto(this HttpRequest request)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while (bytes.Length <= PhotoUploads.MaxBytes
               && (read = await request.Body.ReadAsync(buffer, request.HttpContext.RequestAborted)) > 0)
        {
            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }
}
