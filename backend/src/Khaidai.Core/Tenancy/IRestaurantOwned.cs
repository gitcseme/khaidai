namespace Khaidai.Core.Tenancy;

/// <summary>
/// A row that belongs to one Restaurant. Every query on it is scoped to the Restaurant the unit of work
/// is working for, by an EF Core filter and by Postgres row-level security (ADR 0002).
/// </summary>
public interface IRestaurantOwned
{
    Guid RestaurantId { get; }
}
