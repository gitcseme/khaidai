using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace Khaidai.Core.Tenancy;

/// <summary>A business that subscribes to Khaidai: one tenant of the platform (one location in the MVP).</summary>
public sealed partial class Restaurant : Entity
{
    public required string NameEn { get; set; }

    public required string NameBn { get; set; }

    /// <summary>In the public link khaidai.app/r/&lt;slug&gt;; only Khaidai Admin sets it.</summary>
    public required string Slug { get; set; }

    /// <summary>The part of a city it is in, from Khaidai Admin's Area list; null until its Manager picks one.</summary>
    public Guid? AreaId { get; set; }

    /// <summary>Its street address, as Guests read it on its public page.</summary>
    public string? Address { get; set; }

    /// <summary>The phone number Guests tap to call it from its public page.</summary>
    public string? Phone { get; set; }

    /// <summary>Its opening hours in its own words, such as "Every day 11:00–23:00, Friday from 14:00".</summary>
    public string? OpeningHours { get; set; }

    /// <summary>Its current logo's upload, whose sizes the media store keeps; null for none.</summary>
    public Guid? LogoId { get; set; }

    /// <summary>Its current cover photo's upload, whose sizes the media store keeps; null for none.</summary>
    public Guid? CoverId { get; set; }

    /// <summary>When an Owner or Manager flipped Go live; null before it, while QR codes say "Opening soon".</summary>
    public DateTimeOffset? LiveSince { get; set; }

    /// <summary>When Khaidai Admin took it offline; null while it is online.</summary>
    public DateTimeOffset? OfflineSince { get; set; }

    /// <summary>
    /// Whether Guests may open its Menu, at a Table or from its public link: once it has gone live, and unless
    /// Khaidai Admin has taken it offline. Otherwise both say "Opening soon".
    /// </summary>
    public bool OpenToGuests => Live && !Offline;

    /// <summary><see cref="OpenToGuests"/>, as a query runs it in the database.</summary>
    public static readonly Expression<Func<Restaurant, bool>> IsOpenToGuests =
        r => r.LiveSince != null && r.OfflineSince == null;

    /// <summary>An Owner or Manager has flipped Go live.</summary>
    public bool Live => LiveSince is not null;

    /// <summary>Khaidai Admin has taken it offline.</summary>
    public bool Offline => OfflineSince is not null;

    /// <summary>
    /// Whether Guests find it in the finder while it is open to them; its Owners and Managers may switch it off. Its
    /// public link opens either way.
    /// </summary>
    public bool ListedInFinder { get; set; } = true;

    /// <summary>The language Guests first see the Menu in; they can switch to the other.</summary>
    public Language DefaultLanguage { get; set; } = Language.En;

    /// <summary>
    /// The local time a business day ends at, such as 04:00 for a Restaurant open past midnight: Sold Out resets
    /// then.
    /// </summary>
    public TimeOnly BusinessDayCutoff { get; set; } = DefaultBusinessDayCutoff;

    public static readonly TimeOnly DefaultBusinessDayCutoff = new(4, 0);

    /// <summary>How long a Round may wait for the Kitchen to Accept it before it is raised on Manager screens.</summary>
    public TimeSpan EscalationTime { get; set; } = DefaultEscalationTime;

    public static readonly TimeSpan DefaultEscalationTime = TimeSpan.FromMinutes(3);

    /// <summary>How long an open Order may go without a new Round before it is flagged as an Idle Order.</summary>
    public TimeSpan IdleLimit { get; set; } = DefaultIdleLimit;

    public static readonly TimeSpan DefaultIdleLimit = TimeSpan.FromHours(3);

    /// <summary>
    /// The VAT rate its Bills charge, in percent: 0 (none), 5 or 15. Bangladesh's rates change back and forth, so it
    /// is the Restaurant's setting, not a constant.
    /// </summary>
    public int VatPercent { get; set; }

    /// <summary>Whether Menu prices include VAT: the Bill then extracts VAT from them instead of adding it.</summary>
    public bool PricesIncludeVat { get; set; }

    /// <summary>The service charge its Bills add, in percent of the subtotal.</summary>
    public int ServiceChargePercent { get; set; }

    /// <summary>The Restaurant's own VAT Business Identification Number, printed on its paid Bills; null until set.</summary>
    public string? Bin { get; set; }

    /// <summary>
    /// The number of its latest paid Bill: the counter behind its gapless Bill numbers, locked by the paying
    /// transaction while it takes the next one.
    /// </summary>
    public int LastBillNumber { get; set; }

    /// <summary>
    /// How many photos each of its Menu Items may have, as Khaidai Admin set it to keep storage under control.
    /// Lowering it keeps the photos already there; it only stops new ones.
    /// </summary>
    public int MaxPhotosPerMenuItem { get; set; } = MediaLimits.DefaultMaxPhotosPerMenuItem;

    /// <summary>
    /// Whether its Menu Items may have a video, as Khaidai Admin set it; off at first. Turning it off keeps the videos
    /// already there; it only stops new ones.
    /// </summary>
    public bool VideoAllowed { get; set; }

    /// <summary>Restaurants are in Bangladesh, which keeps one offset from UTC all year.</summary>
    public static readonly TimeSpan LocalOffset = TimeSpan.FromHours(6);

    /// <summary>The Restaurant's wall-clock time at this moment.</summary>
    public static TimeOnly LocalTime(DateTimeOffset moment) => TimeOnly.FromDateTime(moment.ToOffset(LocalOffset).DateTime);

    /// <summary>The calendar day, midnight to midnight, the Restaurant is on at this moment.</summary>
    public static DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(moment.ToOffset(LocalOffset).DateTime);

    /// <summary>The moment the Restaurant's calendar day <paramref name="day"/> begins, in UTC as Postgres keeps it.</summary>
    public static DateTimeOffset LocalDayStart(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), LocalOffset).ToUniversalTime();

    /// <summary>When the business day running at <paramref name="moment"/> ends: the next cut-off after it, in UTC.</summary>
    public DateTimeOffset BusinessDayEnd(DateTimeOffset moment)
    {
        var local = moment.ToOffset(LocalOffset);
        var cutoff = new DateTimeOffset(local.Date + BusinessDayCutoff.ToTimeSpan(), LocalOffset);

        return (cutoff > local ? cutoff : cutoff.AddDays(1)).ToUniversalTime();
    }

    /// <summary>Lowercase letters and digits joined by single hyphens, 3 to 40 characters: "star-kabab-2".</summary>
    public static bool IsWellFormedSlug(string slug) => slug.Length is >= 3 and <= 40 && SlugPattern().IsMatch(slug);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}
