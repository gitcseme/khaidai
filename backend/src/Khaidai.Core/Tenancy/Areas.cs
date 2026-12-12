using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <summary>An Area as Khaidai Admin enters it: its city and its name, each in English and Bangla.</summary>
public sealed record AreaEntry(string CityEn, string CityBn, string NameEn, string NameBn)
{
    /// <summary>As entered, without the spaces around each name.</summary>
    public AreaEntry Trimmed() => new(CityEn.Trim(), CityBn.Trim(), NameEn.Trim(), NameBn.Trim());
}

/// <summary>
/// The Area list (city › area) that Restaurants pick from and Guests filter the finder by. Khaidai Admin keeps it;
/// anyone reads it. It is shared by every Restaurant, so no unit of work needs scoping for it.
/// </summary>
public sealed class Areas(KhaidaiDb db)
{
    private static readonly Refusal Incomplete =
        Refusal.Invalid("An Area needs its city and its name in both Bangla and English.");

    private static readonly Refusal TooLong =
        Refusal.Invalid($"A city or Area name is at most {Area.MaxNameLength} characters.");

    /// <summary>Every Area, by city, then by name, in English.</summary>
    public async Task<IReadOnlyList<Area>> All() =>
        await db.Areas.OrderBy(a => a.CityEn).ThenBy(a => a.NameEn).ToListAsync();

    public async Task<Outcome<Area>> Add(AreaEntry entry)
    {
        if (WhyInvalid(entry) is { } refusal)
        {
            return refusal;
        }

        var trimmed = entry.Trimmed();
        var area = new Area
        {
            Id = Guid.CreateVersion7(),
            CityEn = trimmed.CityEn,
            CityBn = trimmed.CityBn,
            NameEn = trimmed.NameEn,
            NameBn = trimmed.NameBn,
        };
        db.Areas.Add(area);

        return await Save(area);
    }

    /// <summary>Corrects an Area; the Restaurants in it stay in it.</summary>
    public async Task<Outcome<Area>> Change(Guid id, AreaEntry entry)
    {
        if (WhyInvalid(entry) is { } refusal)
        {
            return refusal;
        }

        if (await db.Areas.SingleOrDefaultAsync(a => a.Id == id) is not { } area)
        {
            return Refusal.NotFound();
        }

        var trimmed = entry.Trimmed();
        area.CityEn = trimmed.CityEn;
        area.CityBn = trimmed.CityBn;
        area.NameEn = trimmed.NameEn;
        area.NameBn = trimmed.NameBn;

        return await Save(area);
    }

    /// <summary>Takes an Area off the list; not while a Restaurant is in it.</summary>
    public async Task<Outcome<Saved>> Remove(Guid id)
    {
        if (await db.Areas.SingleOrDefaultAsync(a => a.Id == id) is not { } area)
        {
            return Refusal.NotFound();
        }

        // Restaurants aren't Restaurant-owned rows, so any unit of work sees which are in the Area.
        var inIt = await db.Restaurants.CountAsync(r => r.AreaId == id);
        if (inIt > 0)
        {
            return Refusal.Conflict(
                $"{Named(area)} has {inIt} Restaurant{(inIt == 1 ? "" : "s")} in it. Move them to another Area first.");
        }

        db.Areas.Remove(area);
        await db.SaveChangesAsync();

        return Saved.Now;
    }

    /// <summary>How people read an Area: "Dhaka › Dhanmondi".</summary>
    public static string Named(Area area) => $"{area.CityEn} › {area.NameEn}";

    private async Task<Outcome<Area>> Save(Area area)
    {
        try
        {
            await db.SaveChangesAsync();

            return area;
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is not null)
        {
            db.ChangeTracker.Clear();

            return Refusal.Conflict($"{Named(area)} is on the list already.");
        }
    }

    private static Refusal? WhyInvalid(AreaEntry entry)
    {
        string?[] names = [entry.CityEn, entry.CityBn, entry.NameEn, entry.NameBn];
        if (names.Any(string.IsNullOrWhiteSpace))
        {
            return Incomplete;
        }

        return names.Any(n => n!.Trim().Length > Area.MaxNameLength) ? TooLong : null;
    }
}
