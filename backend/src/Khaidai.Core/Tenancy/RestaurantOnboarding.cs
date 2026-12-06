using Khaidai.Core.Data;
using Khaidai.Core.Staff;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

public sealed record NewRestaurant(string NameEn, string NameBn, string Slug, string OwnerName, string OwnerPhone);

public abstract record CreateRestaurantResult
{
    public sealed record Created(Restaurant Restaurant) : CreateRestaurantResult;

    public sealed record Invalid(string Reason) : CreateRestaurantResult;

    public sealed record SlugTaken : CreateRestaurantResult;

    /// <summary>The Owner's phone number already signs in a Staff member, here or at another Restaurant.</summary>
    public sealed record PhoneTaken : CreateRestaurantResult;
}

/// <summary>
/// Khaidai Admin creates a Restaurant together with its first Owner, who claims the account by choosing a PIN.
/// </summary>
public sealed class RestaurantOnboarding(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>Every Restaurant on Khaidai, by English name, for Khaidai Admin to pick one.</summary>
    public async Task<IReadOnlyList<Restaurant>> All() => await db.Restaurants.OrderBy(r => r.NameEn).ToListAsync();

    public async Task<CreateRestaurantResult> Create(NewRestaurant request)
    {
        if (WhyInvalid(request) is { } reason)
        {
            return new CreateRestaurantResult.Invalid(reason);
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
                ? new CreateRestaurantResult.SlugTaken()
                : new CreateRestaurantResult.PhoneTaken();
        }

        return new CreateRestaurantResult.Created(restaurant);
    }

    private static string? WhyInvalid(NewRestaurant request)
    {
        if (string.IsNullOrWhiteSpace(request.NameEn) || string.IsNullOrWhiteSpace(request.NameBn))
        {
            return "A Restaurant needs its name in both Bangla and English.";
        }

        if (!Restaurant.IsWellFormedSlug(request.Slug))
        {
            return "A slug is 3 to 40 lowercase letters and digits, joined by single hyphens, like star-kabab.";
        }

        if (string.IsNullOrWhiteSpace(request.OwnerName))
        {
            return "The Owner needs a name.";
        }

        if (!PhoneNumber.IsMobile(request.OwnerPhone))
        {
            return "The Owner needs a Bangladeshi mobile number, like 01712345678.";
        }

        return null;
    }
}
