# PostgreSQL as the database

Khaidai's data is relational and transactional (Order → Rounds → lines → Bill → Payments), and the Bill needs a gapless number per Restaurant, assigned inside the paying transaction. We chose PostgreSQL. It handles that with a locked counter row, stores each sent line's frozen Option snapshot in `jsonb`, and searches Restaurant names in Bangla and English with `pg_trgm`, so there is no separate search engine. Row-level security backs up tenant isolation, EF Core (Npgsql) supports it well, and it has no licence cost.

## Considered Options

- **SQL Server**: the natural .NET pairing, but it costs licence money and its fragment search is weaker.
- **A document database**: a poor fit for Bills, Payments and gapless serial numbers.
