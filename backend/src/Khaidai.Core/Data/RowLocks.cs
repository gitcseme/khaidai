using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Khaidai.Core.Data;

/// <summary>
/// Loads a row and locks it until the transaction ends, so changes that check and then write it (counting a
/// wrong PIN, using a setup link, changing a team) happen one after another, however many arrive at once.
/// </summary>
public static class RowLocks
{
    /// <summary>
    /// The one row whose <paramref name="column"/> holds <paramref name="value"/>, locked for this transaction;
    /// null if there is none. The table and column names come from the EF model. Throws outside a transaction,
    /// where the lock would end at once.
    /// </summary>
    public static async Task<T?> LockSingleOrDefault<T, TValue>(
        this DbSet<T> rows,
        Expression<Func<T, TValue>> column,
        TValue value)
        where T : class
    {
        var db = rows.GetService<ICurrentDbContext>().Context;
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A row lock lasts as long as its transaction; begin one first.");
        }

        Expression<Func<TValue>> given = () => value;
        var matches = Expression.Lambda<Func<T, bool>>(Expression.Equal(column.Body, given.Body), column.Parameters);

        // EF hands back a row it already tracks as it was, not as the lock found it; so lock before loading.
        if (rows.Local.Any(matches.Compile()))
        {
            throw new InvalidOperationException("This row was loaded before it was locked; lock it first.");
        }

        // Locks first, then loads through LINQ: EF doesn't read complex properties (such as a Lockout) mapped to
        // their own column names back from raw SQL. Loaded after the lock, the row is the latest committed one.
        await rows.Lock(column, value);

        return await rows.SingleOrDefaultAsync(matches);
    }

    /// <summary>
    /// Locks the rows whose <paramref name="column"/> holds <paramref name="value"/> for this transaction, without
    /// loading them: for a change that must wait its turn but reads what it needs itself. Throws outside a transaction.
    /// </summary>
    public static async Task Lock<T, TValue>(this DbSet<T> rows, Expression<Func<T, TValue>> column, TValue value)
        where T : class
    {
        var db = rows.GetService<ICurrentDbContext>().Context;
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A row lock lasts as long as its transaction; begin one first.");
        }

        var entity = rows.EntityType;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var columnName = entity.GetProperty(MemberOf(column)).GetColumnName(table)!;
        var tableName = table.Schema is null ? Quote(table.Name) : $"{Quote(table.Schema)}.{Quote(table.Name)}";

        // The names come from the EF model, never from a request; the value goes as a parameter.
        var sql = $"SELECT 1 FROM {tableName} WHERE {Quote(columnName)} = {{0}} FOR UPDATE";
        await db.Database.ExecuteSqlRawAsync(sql, value!);
    }

    private static string MemberOf<T, TValue>(Expression<Func<T, TValue>> column) =>
        (column.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : column.Body)
            is MemberExpression member
            ? member.Member.Name
            : throw new ArgumentException("Name one column, such as r => r.Id.", nameof(column));

    private static string Quote(string name) => $"\"{name.Replace("\"", "\"\"")}\"";
}
