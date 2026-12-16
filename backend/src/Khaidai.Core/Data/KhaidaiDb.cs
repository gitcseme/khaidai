using System.Data;
using System.Linq.Expressions;
using Khaidai.Core.Admin;
using Khaidai.Core.Billing;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Planning;
using Khaidai.Core.Sessions;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Khaidai.Core.Data;

/// <remarks>
/// Tenant isolation (ADR 0002): a unit of work sees and writes the rows of one Restaurant only, the one
/// it is scoped to (<see cref="ScopeTo"/>); scoped to none, it sees no Restaurant's rows at all. An EF Core
/// filter on every <see cref="IRestaurantOwned"/> entity scopes each query, and Postgres row-level security
/// (see <see cref="RestaurantScopeInterceptor"/>) blocks whatever a query might still reach.
/// A unit of work is scoped once: in a request, by the Api's route-group seam (<c>RestaurantScope</c>), and
/// Core services only read <see cref="RestaurantId"/>.
/// </remarks>
public sealed class KhaidaiDb(DbContextOptions<KhaidaiDb> options) : DbContext(options)
{
    /// <summary>The Restaurant this unit of work is for; null until it is scoped to one.</summary>
    public Guid? ScopedRestaurantId { get; private set; }

    /// <summary>The Restaurant this unit of work is for; throws while it isn't scoped to one.</summary>
    public Guid RestaurantId =>
        ScopedRestaurantId ?? throw new InvalidOperationException("This unit of work isn't scoped to a Restaurant.");

    public DbSet<Restaurant> Restaurants => Set<Restaurant>();

    public DbSet<Area> Areas => Set<Area>();

    public DbSet<Table> Tables => Set<Table>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<MenuItem> MenuItems => Set<MenuItem>();

    public DbSet<MenuItemPhoto> MenuItemPhotos => Set<MenuItemPhoto>();

    public DbSet<MenuItemVideo> MenuItemVideos => Set<MenuItemVideo>();

    public DbSet<MenuEdit> MenuEdits => Set<MenuEdit>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Round> Rounds => Set<Round>();

    public DbSet<JoinedPhone> JoinedPhones => Set<JoinedPhone>();

    public DbSet<WaiterCall> WaiterCalls => Set<WaiterCall>();

    public DbSet<TableMessage> TableMessages => Set<TableMessage>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<TableCodeGuesses> TableCodeGuesses => Set<TableCodeGuesses>();

    public DbSet<LastRoundFromPhone> LastRoundsFromPhones => Set<LastRoundFromPhone>();

    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<PlanPerson> PlanPeople => Set<PlanPerson>();

    public DbSet<PlanOpening> PlanOpenings => Set<PlanOpening>();

    public DbSet<PlanCodeGuesses> PlanCodeGuesses => Set<PlanCodeGuesses>();

    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();

    public DbSet<StaffSession> StaffSessions => Set<StaffSession>();

    public DbSet<KhaidaiAdmin> KhaidaiAdmins => Set<KhaidaiAdmin>();

    public DbSet<AdminSession> AdminSessions => Set<AdminSession>();

    /// <summary>
    /// Works for <paramref name="restaurantId"/> from now on, in EF queries and the database alike. Scoping again
    /// to the same Restaurant changes nothing; to another one, it throws: a unit of work never changes Restaurant.
    /// </summary>
    public async Task ScopeTo(Guid restaurantId)
    {
        if (ScopedRestaurantId == restaurantId)
        {
            return;
        }

        if (ScopedRestaurantId is not null)
        {
            throw new InvalidOperationException("This unit of work is scoped to another Restaurant already.");
        }

        ScopedRestaurantId = restaurantId;

        if (Database.GetDbConnection().State == ConnectionState.Open)
        {
            await RestaurantScopeInterceptor.SwitchRestaurant(Database.GetDbConnection(), restaurantId);
        }
    }

    /// <summary>Scopes to the Restaurant of the Table with this key; false if there is no such Table.</summary>
    public Task<bool> ScopeToRestaurantOfTable(string tableKey) =>
        ScopeToRestaurantFrom($"SELECT khaidai_restaurant_of_table({tableKey}) AS \"Value\"");

    /// <summary>Scopes to the Restaurant of the Staff member with this phone number; false if there is none.</summary>
    public Task<bool> ScopeToRestaurantOfStaff(string normalizedPhone) =>
        ScopeToRestaurantFrom($"SELECT khaidai_restaurant_of_staff({normalizedPhone}) AS \"Value\"");

    /// <summary>Scopes to the Restaurant of the Staff session with this token hash; false if there is none.</summary>
    public Task<bool> ScopeToRestaurantOfStaffSession(string tokenHash) =>
        ScopeToRestaurantFrom($"SELECT khaidai_restaurant_of_staff_session({tokenHash}) AS \"Value\"");

    /// <summary>Scopes to the Restaurant of the Plan with this key; false if there is no such Plan.</summary>
    public Task<bool> ScopeToRestaurantOfPlan(string planKey) =>
        ScopeToRestaurantFrom($"SELECT khaidai_restaurant_of_plan({planKey}) AS \"Value\"");

    /// <summary>
    /// The Restaurant of the Plan with this key, whichever Restaurant the unit of work is scoped to; null if there is
    /// no such Plan. Only so a Guest at another Restaurant's Table is told where the Plan can be chosen.
    /// </summary>
    public Task<Guid?> RestaurantOfPlan(string planKey) =>
        Database.SqlQuery<Guid?>($"SELECT khaidai_restaurant_of_plan({planKey}) AS \"Value\"").SingleAsync();

    /// <summary>
    /// The Restaurants with a Plan with this Plan Code, whichever Restaurant the unit of work is scoped to. Only so a
    /// Guest at another Restaurant's Table is told where the Plan can be chosen.
    /// </summary>
    public Task<List<Guid>> RestaurantsWithPlanCode(string planCode) =>
        Database.SqlQuery<Guid>($"SELECT khaidai_restaurants_with_plan_code({planCode}) AS \"Value\"").ToListAsync();

    /// <summary>Scopes to the Restaurant with this slug; false if there is none.</summary>
    public async Task<bool> ScopeToRestaurantWithSlug(string slug)
    {
        // Restaurants aren't Restaurant-owned rows, so any unit of work can find one by its slug.
        var restaurantId = await Restaurants.Where(r => r.Slug == slug).Select(r => (Guid?)r.Id).SingleOrDefaultAsync();
        if (restaurantId is null)
        {
            return false;
        }

        await ScopeTo(restaurantId.Value);

        return true;
    }

    /// <summary>
    /// Some requests only say which Restaurant they are for through a key, a phone number or a token. These
    /// database functions see across Restaurants to find it, and tell nothing else.
    /// </summary>
    private async Task<bool> ScopeToRestaurantFrom(FormattableString lookup)
    {
        if (await Database.SqlQuery<Guid?>(lookup).SingleAsync() is not { } restaurantId)
        {
            return false;
        }

        await ScopeTo(restaurantId);

        return true;
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Trigram matching, for the finder's search by name.
        model.HasPostgresExtension("pg_trgm");
        model.HasDbFunction(typeof(Trigrams).GetMethod(nameof(Trigrams.WordSimilarity))!)
            .HasName("word_similarity")
            .IsBuiltIn();

        model.Entity<Restaurant>(e =>
        {
            e.HasIndex(r => r.Slug).IsUnique();

            // The finder searches both names by their trigrams.
            e.HasIndex(r => r.NameEn).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasIndex(r => r.NameBn).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.Property(r => r.DefaultLanguage).HasConversion<string>();
            e.Property(r => r.Bin).HasMaxLength(13);
            e.HasOne<Area>().WithMany().HasForeignKey(r => r.AreaId).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Address).HasMaxLength(RestaurantProfile.MaxAddressLength);
            e.Property(r => r.Phone).HasMaxLength(RestaurantProfile.MaxPhoneLength);
            e.Property(r => r.OpeningHours).HasMaxLength(RestaurantProfile.MaxOpeningHoursLength);
        });

        model.Entity<Area>(e =>
        {
            e.Property(a => a.CityEn).HasMaxLength(Area.MaxNameLength);
            e.Property(a => a.CityBn).HasMaxLength(Area.MaxNameLength);
            e.Property(a => a.NameEn).HasMaxLength(Area.MaxNameLength);
            e.Property(a => a.NameBn).HasMaxLength(Area.MaxNameLength);

            // Each area of a city is on the list once: Dhaka › Dhanmondi, not twice.
            e.HasIndex(a => new { a.CityEn, a.NameEn }).IsUnique();
        });

        model.Entity<Category>(e =>
        {
            BilingualColumns(e, c => c.Name, "Name");
            e.Property(c => c.Colour).HasMaxLength(7);
            e.ComplexProperty(c => c.ServingHours, h =>
            {
                h.Property(x => x.From).HasColumnName("ServingFrom");
                h.Property(x => x.Until).HasColumnName("ServingUntil");
            });
        });

        model.Entity<MenuItem>(e =>
        {
            e.HasOne<Category>().WithMany().HasForeignKey(m => m.CategoryId).OnDelete(DeleteBehavior.Restrict);
            BilingualColumns(e, m => m.Name, "Name");
            BilingualColumns(e, m => m.ShortDescription, "ShortDescription");
            BilingualColumns(e, m => m.LongDescription, "LongDescription");
            BilingualColumns(e, m => m.Ingredients, "Ingredients");
            e.HasMany(m => m.OptionGroups).WithOne().HasForeignKey(g => g.MenuItemId);
            e.HasMany(m => m.Photos).WithOne().HasForeignKey(p => p.MenuItemId);
            e.HasOne(m => m.Video).WithOne().HasForeignKey<MenuItemVideo>(v => v.MenuItemId);
        });

        model.Entity<MenuItemPhoto>(e =>
        {
            e.HasIndex(p => new { p.MenuItemId, p.Position });
            e.Property(p => p.OriginalKey).HasMaxLength(300);
            e.Ignore(p => p.Ready);

            // What the worker looks for: photos whose sizes aren't made yet.
            e.HasIndex(p => p.RestaurantId).HasFilter("\"SizesMadeAt\" IS NULL");
        });

        model.Entity<MenuItemVideo>(e =>
        {
            // One video per Menu Item: the relationship makes MenuItemId unique.
            e.Property(v => v.OriginalKey).HasMaxLength(300);
            e.Ignore(v => v.Ready);
            e.Ignore(v => v.PosterDue);
            e.Ignore(v => v.SourceKey);
            e.Ignore(v => v.Keys);
            MadeVideoColumns(e, v => v.Small, "Small");
            MadeVideoColumns(e, v => v.Large, "Large");

            // What the worker looks for: videos whose sizes or poster aren't made yet.
            e.HasIndex(v => v.RestaurantId)
                .HasFilter("\"SizesMadeAt\" IS NULL OR \"PosterMadeAtMs\" IS DISTINCT FROM \"PosterAtMs\"");
        });

        model.Entity<OptionGroup>(e =>
        {
            e.ToTable("OptionGroups");
            BilingualColumns(e, g => g.Name, "Name");
            e.HasMany(g => g.Options).WithOne().HasForeignKey(o => o.OptionGroupId);
            e.Ignore(g => g.MostPicks);
        });

        model.Entity<Option>(e =>
        {
            e.ToTable("Options");
            BilingualColumns(e, o => o.Name, "Name");
        });

        model.Entity<MenuEdit>(e =>
        {
            e.Property(m => m.EditorKind).HasConversion<string>();
            e.HasIndex(m => new { m.RestaurantId, m.At });
        });

        model.Entity<Table>(e =>
        {
            e.HasIndex(t => t.Key).IsUnique();
            e.Property(t => t.Label).HasMaxLength(TableSetup.MaxLabelLength);
            e.Property(t => t.Code).HasMaxLength(Table.CodeLength);

            // Labels are unique among the Tables still in use; a deleted Table's label can be used again.
            e.HasIndex(t => new { t.RestaurantId, t.Label })
                .IsUnique()
                .HasFilter("\"DeletedAt\" IS NULL");
        });

        model.Entity<JoinedPhone>(e =>
        {
            e.HasOne<Table>().WithMany().HasForeignKey(p => p.TableId);
            e.HasIndex(p => new { p.TableId, p.VisitId, p.DeviceToken }).IsUnique();
            e.Property(p => p.Name).HasMaxLength(JoinedPhone.MaxNameLength);
            e.ComplexCollection(p => p.Cart, c => c.ToJson());
            e.Property(p => p.RemoveReason).HasMaxLength(Order.MaxReasonLength);
        });

        model.Entity<TableCodeGuesses>(e =>
        {
            e.HasIndex(g => new { g.RestaurantId, g.DeviceToken }).IsUnique();
            LockoutColumns(e, g => g.Lockout, wrongTries: "WrongTries");
        });

        model.Entity<LastRoundFromPhone>(e =>
        {
            e.HasIndex(l => new { l.RestaurantId, l.DeviceToken, l.IpAddress }).IsUnique();
            e.Property(l => l.IpAddress).HasMaxLength(LastRoundFromPhone.MaxIpAddressLength);
        });

        model.Entity<Order>(e =>
        {
            e.HasOne<Table>().WithMany().HasForeignKey(o => o.TableId);

            // A Table has at most one open Order.
            e.HasIndex(o => o.TableId)
                .IsUnique()
                .HasFilter("\"ClosedAt\" IS NULL");

            // Bill numbers are a gapless serial per Restaurant: no two paid Bills share one.
            e.HasIndex(o => new { o.RestaurantId, o.BillNumber })
                .IsUnique()
                .HasFilter("\"BillNumber\" IS NOT NULL");
            e.Property(o => o.PaidRestaurantBin).HasMaxLength(Order.MaxBinLength);
            e.Property(o => o.VatChallanNumber).HasMaxLength(Order.MaxVatChallanLength);
            e.Property(o => o.BuyerName).HasMaxLength(Order.MaxBuyerNameLength);
            e.Property(o => o.BuyerBin).HasMaxLength(Order.MaxBinLength);
            e.Property(o => o.DiscountReason).HasMaxLength(Order.MaxReasonLength);
            e.Property(o => o.ReopenReason).HasMaxLength(Order.MaxReasonLength);
            e.Property(o => o.ClearReason).HasMaxLength(Order.MaxReasonLength);
        });

        model.Entity<Payment>(e =>
        {
            e.HasOne<Order>().WithMany().HasForeignKey(p => p.OrderId);
            e.HasIndex(p => p.OrderId);
            e.Property(p => p.Method).HasConversion<string>().HasMaxLength(10);
        });

        model.Entity<Round>(e =>
        {
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.GuestName).HasMaxLength(JoinedPhone.MaxNameLength);
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId);
            e.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RoundId);
            e.ComplexCollection(r => r.Steps, s => s.ToJson());
            e.Property(r => r.VoidReason).HasConversion<string>();
        });

        model.Entity<RoundLine>(e =>
        {
            e.HasOne<MenuItem>()
                .WithMany()
                .HasForeignKey(l => l.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(l => l.Options).WithOne().HasForeignKey(o => o.RoundLineId);
            e.Property(l => l.VoidReason).HasConversion<string>();
        });

        // No reference to the Option: it is frozen as it was, and the Option may be changed or removed since.
        model.Entity<RoundLineOption>(e => e.ToTable("RoundLineOptions"));

        model.Entity<WaiterCall>(e =>
        {
            e.HasOne<JoinedPhone>().WithMany().HasForeignKey(c => c.JoinedPhoneId);
            e.Property(c => c.GuestName).HasMaxLength(JoinedPhone.MaxNameLength);
            e.HasIndex(c => new { c.VisitId, c.CalledAt });

            // A Table's visit has at most one open Waiter Call.
            e.HasIndex(c => c.VisitId)
                .IsUnique()
                .HasFilter("\"GoingAt\" IS NULL AND \"CancelledAt\" IS NULL");
        });

        model.Entity<TableMessage>(e =>
        {
            e.HasOne<Table>().WithMany().HasForeignKey(m => m.TableId);
            e.Property(m => m.Preset).HasConversion<string>().HasMaxLength(30);
            e.Property(m => m.Text).HasMaxLength(TableMessage.MaxTextLength);

            // The limit counts one Table's recent messages; the phones read their visit's.
            e.HasIndex(m => new { m.TableId, m.SentAt });
            e.HasIndex(m => new { m.VisitId, m.SentAt });
        });

        model.Entity<Plan>(e =>
        {
            e.HasIndex(p => p.Key).IsUnique();
            e.Property(p => p.Key).HasMaxLength(Plan.KeyLength);
            e.Property(p => p.Code).HasMaxLength(Plan.CodeLength);
            e.Property(p => p.Name).HasMaxLength(Plan.MaxNameLength);
            e.Ignore(p => p.AvailableUntil);

            // A Plan Code brings back one Plan at its Restaurant.
            e.HasIndex(p => new { p.RestaurantId, p.Code }).IsUnique();

            // What the deletion job looks for: Plans nobody has changed for a while.
            e.HasIndex(p => p.ChangedAt);
        });

        model.Entity<PlanPerson>(e =>
        {
            e.HasOne<Plan>().WithMany().HasForeignKey(p => p.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => new { p.PlanId, p.DeviceToken }).IsUnique();
            e.Property(p => p.Name).HasMaxLength(PlanPerson.MaxNameLength);
            e.ComplexCollection(p => p.Picks, c => c.ToJson());
        });

        model.Entity<PlanOpening>(e =>
        {
            e.HasOne<Plan>().WithMany().HasForeignKey(o => o.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(o => new { o.PlanId, o.DeviceToken }).IsUnique();

            // "Choose Plan" lists one phone's Plans at one Restaurant.
            e.HasIndex(o => new { o.RestaurantId, o.DeviceToken });
        });

        model.Entity<PlanCodeGuesses>(e =>
        {
            e.HasIndex(g => new { g.RestaurantId, g.DeviceToken }).IsUnique();
            LockoutColumns(e, g => g.Lockout, wrongTries: "WrongTries");
        });

        model.Entity<StaffMember>(e =>
        {
            e.HasIndex(s => s.Phone).IsUnique();
            LockoutColumns(e, s => s.Lockout, wrongTries: "WrongPins");
        });

        model.Entity<StaffSession>(e =>
        {
            e.HasOne<StaffMember>().WithMany().HasForeignKey(s => s.StaffMemberId);
            e.HasIndex(s => s.TokenHash).IsUnique();
        });

        model.Entity<KhaidaiAdmin>(e =>
        {
            e.HasIndex(a => a.Email).IsUnique();
            LockoutColumns(e, a => a.Lockout, wrongTries: "WrongAttempts");
        });

        model.Entity<AdminSession>(e =>
        {
            e.HasOne<KhaidaiAdmin>().WithMany().HasForeignKey(s => s.KhaidaiAdminId);
            e.HasIndex(s => s.TokenHash).IsUnique();
        });

        ScopeEveryRestaurantOwnedEntity(model);
    }

    /// <summary>A Menu text in two columns, such as NameEn and NameBn.</summary>
    private static void BilingualColumns<T>(
        EntityTypeBuilder<T> entity,
        Expression<Func<T, Bilingual?>> text,
        string prefix)
        where T : class =>
        entity.ComplexProperty(text, t =>
        {
            t.Property(b => b.En).HasColumnName($"{prefix}En");
            t.Property(b => b.Bn).HasColumnName($"{prefix}Bn");
        });

    /// <summary>One size made of a Menu video in its video's own columns, such as SmallWidth, SmallHeight, SmallBytes.</summary>
    private static void MadeVideoColumns(
        EntityTypeBuilder<MenuItemVideo> video,
        Expression<Func<MenuItemVideo, MadeVideoFile>> file,
        string prefix) =>
        video.ComplexProperty(file, f =>
        {
            f.Property(x => x.Width).HasColumnName($"{prefix}Width");
            f.Property(x => x.Height).HasColumnName($"{prefix}Height");
            f.Property(x => x.Bytes).HasColumnName($"{prefix}Bytes");
        });

    /// <summary>A sign-in's lockout in the account's own columns: its wrong tries, and LockedUntil.</summary>
    private static void LockoutColumns<T>(
        EntityTypeBuilder<T> entity,
        Expression<Func<T, Lockout?>> lockout,
        string wrongTries)
        where T : class =>
        entity.ComplexProperty(lockout, l =>
        {
            l.Property(x => x.WrongTries).HasColumnName(wrongTries);
            l.Property(x => x.LockedUntil).HasColumnName(nameof(Lockout.LockedUntil));
        });

    /// <summary>Every query on Restaurant-owned rows sees those of the unit of work's Restaurant only.</summary>
    private void ScopeEveryRestaurantOwnedEntity(ModelBuilder model)
    {
        var owned = model.Model.GetEntityTypes()
            .Where(t => typeof(IRestaurantOwned).IsAssignableFrom(t.ClrType))
            .ToList();

        foreach (var type in owned)
        {
            model.Entity(type.ClrType)
                .HasOne(typeof(Restaurant))
                .WithMany()
                .HasForeignKey(nameof(IRestaurantOwned.RestaurantId));

            // row => (Guid?)row.RestaurantId == this.ScopedRestaurantId: a property of the context, so EF reads
            // it again for every unit of work, and an unscoped one matches no row instead of throwing.
            var row = Expression.Parameter(type.ClrType, "row");
            var scoped = Expression.Equal(
                Expression.Convert(Expression.Property(row, nameof(IRestaurantOwned.RestaurantId)), typeof(Guid?)),
                Expression.Property(Expression.Constant(this), nameof(ScopedRestaurantId)));

            model.Entity(type.ClrType).HasQueryFilter(Expression.Lambda(scoped, row));
        }
    }
}
