using System.Text.RegularExpressions;
using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Tenancy;

/// <summary>A profile as an Owner or Manager enters it; blank texts are left out.</summary>
public sealed record ProfileEntry(
    string NameEn,
    string NameBn,
    Guid? AreaId,
    string? Address,
    string? Phone,
    string? OpeningHours);

/// <summary>
/// What Guests read about a Restaurant on its public page: its names, its Area from Khaidai Admin's list, address,
/// phone, opening hours, logo and cover photo. Its Owners and Managers set it; its slug is Khaidai Admin's alone.
/// The sizes of a logo or cover are made as it is uploaded, so the page shows it at once. The unit of work is
/// scoped to the Restaurant already.
/// </summary>
public sealed partial class RestaurantProfile(KhaidaiDb db, IMediaStore store, ILogger<RestaurantProfile> logger)
{
    public const int MaxNameLength = 100;
    public const int MaxAddressLength = 200;
    public const int MaxPhoneLength = 20;
    public const int MaxOpeningHoursLength = 300;

    private static readonly Refusal BadPhone = Refusal.Invalid(
        "A phone number is digits, with spaces, hyphens or a leading +, such as 01711-000000.");

    public Task<Restaurant> Get() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);

    public async Task<Outcome<Restaurant>> Change(ProfileEntry entry)
    {
        var address = Clean(entry.Address);
        var phone = Clean(entry.Phone);
        var hours = Clean(entry.OpeningHours);

        if (string.IsNullOrWhiteSpace(entry.NameEn) || string.IsNullOrWhiteSpace(entry.NameBn))
        {
            return Refusal.Invalid("A Restaurant needs its name in both Bangla and English.");
        }

        if (entry.NameEn.Trim().Length > MaxNameLength || entry.NameBn.Trim().Length > MaxNameLength)
        {
            return Refusal.Invalid($"A Restaurant's name is at most {MaxNameLength} characters.");
        }

        if (address?.Length > MaxAddressLength)
        {
            return Refusal.Invalid($"An address is at most {MaxAddressLength} characters.");
        }

        if (phone is not null && (phone.Length > MaxPhoneLength || !PhonePattern().IsMatch(phone)))
        {
            return BadPhone;
        }

        if (hours?.Length > MaxOpeningHoursLength)
        {
            return Refusal.Invalid($"Opening hours are at most {MaxOpeningHoursLength} characters.");
        }

        if (entry.AreaId is { } areaId && !await db.Areas.AnyAsync(a => a.Id == areaId))
        {
            return Refusal.Invalid("Pick the Area from the list.");
        }

        var restaurant = await Get();
        restaurant.NameEn = entry.NameEn.Trim();
        restaurant.NameBn = entry.NameBn.Trim();
        restaurant.AreaId = entry.AreaId;
        restaurant.Address = address;
        restaurant.Phone = phone;
        restaurant.OpeningHours = hours;
        await db.SaveChangesAsync();

        return restaurant;
    }

    /// <summary>
    /// Makes the sizes of an uploaded logo or cover and puts it in place of the one before, whose files go.
    /// </summary>
    public async Task<Outcome<Restaurant>> SetPhoto(ProfilePhoto photo, byte[] content, string? contentType)
    {
        if (PhotoUploads.Check(content, contentType, photo.Largest.Width, photo.Largest.Height)
            is Outcome<string>.Refused refused)
        {
            return refused.Refusal;
        }

        var restaurant = await Get();
        var uploadId = Guid.CreateVersion7();
        foreach (var size in photo.Sizes)
        {
            var resized = Images.CoverAsWebp(content, size.Width, size.Height, size.Quality);
            await store.Put(photo.KeyOf(restaurant.Id, uploadId, size), resized);
        }

        var before = Swap(restaurant, photo, uploadId);
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            await DeleteFiles(photo, restaurant.Id, uploadId);
            throw;
        }

        await DeleteFiles(photo, restaurant.Id, before);

        return restaurant;
    }

    /// <summary>Removes the logo or cover, with its files.</summary>
    public async Task<Restaurant> RemovePhoto(ProfilePhoto photo)
    {
        var restaurant = await Get();
        var before = Swap(restaurant, photo, null);
        await db.SaveChangesAsync();
        await DeleteFiles(photo, restaurant.Id, before);

        return restaurant;
    }

    /// <summary>Puts <paramref name="uploadId"/> in the photo's place; returns the upload that was there.</summary>
    private static Guid? Swap(Restaurant restaurant, ProfilePhoto photo, Guid? uploadId)
    {
        var before = photo.UploadOf(restaurant);
        photo.SetUpload(restaurant, uploadId);

        return before;
    }

    /// <summary>
    /// Deletes an upload's files once nothing points at them. Best effort: a file left behind is only storage, so a
    /// failure is logged rather than failing the request.
    /// </summary>
    private async Task DeleteFiles(ProfilePhoto photo, Guid restaurantId, Guid? uploadId)
    {
        if (uploadId is not { } id)
        {
            return;
        }

        foreach (var key in photo.KeysOf(restaurantId, id))
        {
            try
            {
                await store.Delete(key);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Couldn't delete {Key} of a replaced {Photo}.", key, photo.Folder);
            }
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Digits, with spaces or hyphens between them and an optional leading +: 6 to 15 digits in all.</summary>
    [GeneratedRegex(@"^\+?(\d[ -]?){5,14}\d$")]
    private static partial Regex PhonePattern();
}
