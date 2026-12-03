# Tenants share one database and one schema

Each Restaurant is a tenant, but all tenants live in one Postgres database and one schema. Every tenant-owned row carries `RestaurantId`. EF Core global query filters scope every query, and Postgres row-level security catches any query that slips past them. A schema or database per tenant would isolate more strongly, but it makes migrations painful across many small tenants. It also breaks what is shared across tenants by design: the Restaurant finder, Plans, the Area list and Khaidai Admin's views across Restaurants.

## Consequences

- A missing `RestaurantId` filter is a data leak, so RLS stays on even though the EF filters "should" be enough. Don't remove it as redundant.
