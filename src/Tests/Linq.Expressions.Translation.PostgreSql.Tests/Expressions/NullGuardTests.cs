namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A conditional that is NULL where a value is NULL and that value otherwise, as a
// nullable cell is read (text == null ? null : value), is the value itself, so that
// an index on a column serves a comparison of it; any other conditional stays a CASE.
public sealed record NullGuardTests
{
    private static readonly DateTime Moment = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ReadsAGuardedValueAsTheValue()
    {
        Expression query = Orders
            .Select(o => o.Priority == null ? null : (int?)o.Priority.Value)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Priority"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAGuardedColumnGivenTheKindUtcAsTheColumnAtTheUtcOffset()
    {
        Expression query = Readings
            .Select(r =>
                r.CheckedAt == null
                    ? null
                    : (DateTime?)DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CheckedAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAValueGuardedTheOtherWayAsTheValue()
    {
        Expression query = Readings
            .Select(r =>
                r.CheckedAt != null
                    ? (DateTime?)
                        DateTime.SpecifyKind((DateTime)r.CheckedAt, DateTimeKind.Utc)
                    : null
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CheckedAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesAGuardedColumnAsTheColumn()
    {
        Expression query = Readings
            .Where(r =>
                (
                    r.CheckedAt == null
                        ? null
                        : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                ) == Moment
            )
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE t0."CheckedAt" = TIMESTAMP '2024-01-01 00:00:00'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersAGuardedColumnReadThroughAProjectionByARange()
    {
        Expression query = Readings
            .Select(r => new
            {
                r.Id,
                At = r.CheckedAt == null
                    ? null
                    : (DateTime?)
                        DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
            })
            .Where(x => x.At >= Moment && x.At < Moment.AddDays(1))
            .Select(x => x.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE (t0."CheckedAt" >= TIMESTAMP '2024-01-01 00:00:00') AND (t0."CheckedAt" < TIMESTAMP '2024-01-02 00:00:00')
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TestsAGuardedColumnForNullAsTheColumn()
    {
        Expression query = Readings
            .Where(r =>
                (
                    r.CheckedAt == null
                        ? null
                        : (DateTime?)
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                ) == null
            )
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE t0."CheckedAt" IS NULL
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GroupsByAGuardedColumnAsTheColumn()
    {
        Expression query = Readings
            .GroupBy(r =>
                r.CheckedAt == null
                    ? null
                    : (DateTime?)DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
            )
            .Select(g => new { g.Key, Count = g.Count() })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CheckedAt" AT TIME ZONE 'UTC' AS "Key", CAST(COUNT(*) AS integer) AS "Count"
                FROM "Reading" AS t0
                GROUP BY t0."CheckedAt"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsOnAGuardedColumnAsTheColumn()
    {
        Expression query = Readings
            .Join(
                Readings,
                r =>
                    r.CheckedAt == null
                        ? null
                        : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                s => (DateTime?)DateTime.SpecifyKind(s.TakenAt, DateTimeKind.Utc),
                (r, s) => new { r.Id, Other = s.Id }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t1."Id" AS "Other"
                FROM "Reading" AS t0
                INNER JOIN "Reading" AS t1 ON t0."CheckedAt" = t1."TakenAt"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsAConditionalThatComputesWithTheGuardedValue()
    {
        Expression query = Orders
            .Select(o => o.Priority == null ? null : o.Priority + 1)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Priority" IS NULL THEN NULL ELSE t0."Priority" + 1 END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsAConditionalThatGivesAValueForNull()
    {
        Expression query = Orders
            .Select(o => o.Priority == null ? 0 : o.Priority.Value)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Priority" IS NULL THEN 0 ELSE t0."Priority" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsAConditionalThatReadsAnotherValue()
    {
        Expression query = Orders
            .Select(o => o.Discount == null ? null : o.Priority)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Discount" IS NULL THEN NULL ELSE t0."Priority" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsAConditionalOfSeveralBranches()
    {
        Expression query = Orders
            .Select(o =>
                o.Priority == null ? null
                : o.Quantity > 1 ? (int?)o.Priority.Value
                : null
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Priority" IS NULL THEN NULL WHEN t0."Quantity" > 1 THEN t0."Priority" ELSE NULL END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAGuardedColumnGivenTheKindUnspecifiedAgainAsTheColumn()
    {
        Expression query = Readings
            .Select(r =>
                r.CheckedAt == null
                    ? null
                    : (DateTime?)
                        DateTime.SpecifyKind(
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                            DateTimeKind.Unspecified
                        )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CheckedAt"
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The value is as nullable as the guarded one: two nulls are equal.
    [Fact]
    public void ComparesAGuardedColumnAsANullableValue()
    {
        Expression query = Readings
            .Where(r =>
                (
                    r.CheckedAt == null
                        ? null
                        : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                ) == r.CheckedAt
            )
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE t0."CheckedAt" IS NOT DISTINCT FROM t0."CheckedAt"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
