namespace Linq.Expressions.Translation.PostgreSql.Tests.Model;

// Unsigned integers, which PostgreSQL has none of: a uint column is a bigint and a
// ulong column a numeric(20).
public sealed record Counter
{
    public int Id { get; init; }

    public uint Hits { get; init; }

    public ulong Bytes { get; init; }

    public uint? Limit { get; init; }

    public ulong? Quota { get; init; }

    public int Shift { get; init; }
}
