namespace Khaidai.Core.Data;

/// <summary>
/// Postgres trigram matching (the pg_trgm extension), for queries: it finds names by their parts and through typos,
/// in Bangla as in English.
/// </summary>
public static class Trigrams
{
    /// <summary>
    /// pg_trgm's word_similarity: how well <paramref name="query"/> matches the best part of <paramref name="text"/>,
    /// from 0 to 1, ignoring case. Only for EF Core queries, which run it in the database.
    /// </summary>
    public static float WordSimilarity(string query, string text) =>
        throw new NotSupportedException("Only Postgres works this out, in an EF Core query.");
}
