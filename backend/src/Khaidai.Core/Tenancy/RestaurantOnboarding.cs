using Khaidai.Core.Data;
using Khaidai.Core.Staff;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

public sealed record NewRestaurant(string NameEn, string NameBn, string Slug, string OwnerName, string OwnerPhone);

/// <summary>
/// Khaidai Admin creates a Restaurant together with its first Owner, who claims the account by choosing a PIN, and
/// alone changes its slug later.
/// </summary>
public sealed class RestaurantOnboarding(KhaidaiDb db, TimeProvider clock)
{
    private static readonly Refusal BadSlug = Refusal.Invalid(
        "A slug is 3 to 40 lowercase letters and digits, joined by single hyphens, like star-kabab.");

    private static readonly Refusal SlugTaken = Refusal.Conflict("Another Restaurant has that slug.");

    /// <summary>Every Restaurant on Khaidai, by English name, for Khaidai Admin to pick one.</summary>
    public async Task<IReadOnlyList<Restaurant>> All() => await db.Restaurants.OrderBy(r => r.NameEn).ToListAsync();

    public async Task<Outcome<Restaurant>> Create(NewRestaurant request)
    {
        if (WhyInvalid(request) is { } reason)
        {
            return Refusal.Invalid(reason);
        }

        var restaurant = new Restaurant
        {
            Id = Guid.CreateVersion7(),
            NameEn = request.NameEn.Trim(),
            NameBn = request.NameBn.Trim(),
            Slug = request.Slug,
        };

        var owner = StaffMember.Add(
            restaurant.Id,
            request.OwnerName.Trim(),
            request.OwnerPhone,
            StaffRoles.Owner,
            clock.GetUtcNow());

        db.AddRange(restaurant, owner);
        await db.ScopeTo(restaurant.Id);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is { } unique)
        {
            db.ChangeTracker.Clear();

            return unique.TableName == "Restaurants"
                ? SlugTaken
                : Refusal.Conflict(PhoneNumber.Taken);
        }

        return restaurant;
    }

    /// <summary>
    /// Gives the Restaurant a new slug, which breaks its old public link on every poster: Khaidai Admin's to do
    /// alone, and deliberately. The unit of work is scoped to the Restaurant already.
    /// </summary>
    public async Task<Outcome<Restaurant>> ChangeSlug(string slug)
    {
        if (!Restaurant.IsWellFormedSlug(slug))
        {
            return BadSlug;
        }

        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        restaurant.Slug = slug;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is not null)
        {
            db.ChangeTracker.Clear();

            return SlugTaken;
        }

        return restaurant;
    }

    private static string? WhyInvalid(NewRestaurant request)
    {
        if (string.IsNullOrWhiteSpace(request.NameEn) || string.IsNullOrWhiteSpace(request.NameBn))
        {
            return "A Restaurant needs its name in both Bangla and English.";
        }

        if (!Restaurant.IsWellFormedSlug(request.Slug))
        {
            return BadSlug.Message;
        }

        if (string.IsNullOrWhiteSpace(request.OwnerName))
        {
            return "The Owner needs a name.";
        }

        if (!PhoneNumber.IsMobile(request.OwnerPhone))
        {
            return PhoneNumber.MobileNeeded("The Owner");
        }

        return null;
    }
}
