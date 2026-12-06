using Khaidai.Core.Admin;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Data;

/// <remarks>
/// Tenant isolation (ADR 0002): queries are scoped by RestaurantId by hand for now. EF Core global
/// query filters and Postgres row-level security arrive with ticket #3, before any tenant-facing endpoint grows.
/// </remarks>
public sealed class KhaidaiDb(DbContextOptions<KhaidaiDb> options) : DbContext(options)
{
    public DbSet<Restaurant> Restaurants => Set<Restaurant>();

    public DbSet<Table> Tables => Set<Table>();

    public DbSet<MenuItem> MenuItems => Set<MenuItem>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Round> Rounds => Set<Round>();

    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();

    public DbSet<StaffSession> StaffSessions => Set<StaffSession>();

    public DbSet<KhaidaiAdmin> KhaidaiAdmins => Set<KhaidaiAdmin>();

    public DbSet<AdminSession> AdminSessions => Set<AdminSession>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Restaurant>(e =>
        {
            e.HasIndex(r => r.Slug).IsUnique();
        });

        model.Entity<Table>(e =>
        {
            e.HasIndex(t => t.Key).IsUnique();
            e.HasOne<Restaurant>().WithMany().HasForeignKey(t => t.RestaurantId);
        });

        model.Entity<MenuItem>(e =>
        {
            e.HasOne<Restaurant>().WithMany().HasForeignKey(m => m.RestaurantId);
        });

        model.Entity<Order>(e =>
        {
            e.HasOne<Restaurant>().WithMany().HasForeignKey(o => o.RestaurantId);
            e.HasOne<Table>().WithMany().HasForeignKey(o => o.TableId);

            // A Table has at most one open Order.
            e.HasIndex(o => o.TableId)
                .IsUnique()
                .HasFilter("\"ClosedAt\" IS NULL");
        });

        model.Entity<Round>(e =>
        {
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasOne<Restaurant>().WithMany().HasForeignKey(r => r.RestaurantId);
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId);
            e.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RoundId);
        });

        model.Entity<RoundLine>(e =>
        {
            e.HasOne<MenuItem>()
                .WithMany()
                .HasForeignKey(l => l.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<StaffMember>(e =>
        {
            e.HasOne<Restaurant>().WithMany().HasForeignKey(s => s.RestaurantId);
            e.HasIndex(s => s.Phone).IsUnique();
        });

        model.Entity<StaffSession>(e =>
        {
            e.HasOne<StaffMember>().WithMany().HasForeignKey(s => s.StaffMemberId);
            e.HasIndex(s => s.TokenHash).IsUnique();
        });

        model.Entity<KhaidaiAdmin>(e =>
        {
            e.HasIndex(a => a.Email).IsUnique();
        });

        model.Entity<AdminSession>(e =>
        {
            e.HasOne<KhaidaiAdmin>().WithMany().HasForeignKey(s => s.KhaidaiAdminId);
            e.HasIndex(s => s.TokenHash).IsUnique();
        });
    }
}
