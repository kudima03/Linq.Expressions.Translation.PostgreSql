namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// #184: an integer literal is an integer up to 32 bits, which a long or a uint of
// that size is not, and a double is written as a numeric literal. PostgreSQL types
// such a literal from what stands beside it (a column of its type in an operation,
// the other side of a set operation); where nothing does, it computes in the type
// of the literal, 100000 * 100000 overflows as an integer and 0.1 * 3 is exactly
// 0.3. There it is cast to its own type.
public sealed record LooseConstantTypeTests
{
    [Fact]
    public void MultipliesALongGroupKeyConstantAsABigint()
    {
        Expression query = Orders
            .GroupBy(o => 100000L)
            .Select(g => g.Key * g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(100000 AS bigint) * 100000
                FROM "Order" AS t0
                GROUP BY CAST(1 AS integer)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsALongGroupKeyConstantAsABigint()
    {
        Expression query = Orders
            .GroupBy(o => 100000L)
            .Select(g => g.Key << 20)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(100000 AS bigint) << 20
                FROM "Order" AS t0
                GROUP BY CAST(1 AS integer)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AddsUnsignedGroupKeyConstantsAsBigints()
    {
        Expression query = Orders
            .GroupBy(o => 2000000000u)
            .Select(g => g.Key + g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (CAST(2000000000 AS bigint) + 2000000000) & 4294967295
                FROM "Order" AS t0
                GROUP BY CAST(1 AS integer)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void MultipliesConditionalsOfLongConstantsAsBigints()
    {
        Expression query = Orders
            .Select(o => (o.IsPaid ? 100000L : 200000L) * (o.IsPaid ? 300000L : 400000L))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(CASE WHEN t0."IsPaid" THEN 100000 ELSE 200000 END AS bigint) * CASE WHEN t0."IsPaid" THEN 300000 ELSE 400000 END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesALongConstantColumnOfADerivedQuery()
    {
        Expression query = Orders
            .Select(o => new { K = 100000L, o.Id })
            .DistinctBy(x => x.Id)
            .OrderBy(x => x.Id)
            .Skip(1)
            .Select(x => x.K * x.K)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."K" * t1."K"
                FROM (
                    SELECT DISTINCT ON (t0."Id") CAST(100000 AS bigint) AS "K", t0."Id"
                    FROM "Order" AS t0
                ) AS t1
                ORDER BY t1."Id"
                OFFSET 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesALongConstantReadByAnOrderedFirst()
    {
        Expression query = Customers
            .Select(c => Orders.OrderBy(x => x.Id).Select(x => 100000L).First() * 100000L)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT CAST(100000 AS bigint) FROM "Order" AS t1 ORDER BY t1."Id" LIMIT 1) * 100000
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The sum of integers is a bigint whatever their type: its argument is left as it is.
    [Fact]
    public void TypesLongConstantsAggregatedByAGroup()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                Greatest = g.Max(o => 100000L),
                First = g.OrderBy(o => o.Id).Select(o => 100000L).First(),
                Sum = g.Sum(o => 100000L),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MAX(CAST(100000 AS bigint)) AS "Greatest", (ARRAY_AGG(CAST(100000 AS bigint) ORDER BY t0."Id"))[1] AS "First", CAST(COALESCE(SUM(100000), 0) AS bigint) AS "Sum"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesALongConstantReadByLead()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                rows => rows.OrderBy(o => o.Id),
                null,
                (o, w) => new { Next = w.Lead(x => 100000L, 1, 0L) }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LEAD(CAST(100000 AS bigint), 1, 0) OVER (ORDER BY t0."Id") AS "Next"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The sides of a set operation type its columns together: one side typed is enough.
    [Fact]
    public void TypesTheLongConstantsOfConcatenatedQueriesOnTheFirstSide()
    {
        Expression query = Orders
            .Select(o => new { K = 100000L })
            .Concat(Orders.Select(o => new { K = 200000L }))
            .Select(x => x.K * x.K)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."K" * t2."K"
                FROM (
                    SELECT CAST(100000 AS bigint) AS "K" FROM "Order" AS t0
                    UNION ALL
                    SELECT 200000 AS "K" FROM "Order" AS t1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesALongConstantOfAConcatenatedQueryBesideAColumn()
    {
        Expression query = Orders
            .Select(o => new { K = 100000L })
            .Concat(Orders.Select(o => new { K = o.Points }))
            .Select(x => x.K * x.K)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."K" * t2."K"
                FROM (
                    SELECT 100000 AS "K" FROM "Order" AS t0
                    UNION ALL
                    SELECT t1."Points" AS "K" FROM "Order" AS t1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesALongConstantBesideAColumn()
    {
        Expression query = Orders
            .Select(o => new { Product = o.Points * 100000L, Above = o.Points > 100000L })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Points" * 100000 AS "Product", t0."Points" > 100000 AS "Above"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void MultipliesADoubleConstantColumnAsADouble()
    {
        Expression query = Orders
            .Select(o => new { K = 0.1, o.Id })
            .OrderBy(x => x.Id)
            .Take(3)
            .Select(x => x.K * 3.0)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(0.1 AS double precision) * 3
                FROM "Order" AS t0
                ORDER BY t0."Id"
                LIMIT 3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesADoubleConstantAsADouble()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new { Sum = g.Sum(o => 0.1), Mean = g.Average(o => 0.1) })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(SUM(CAST(0.1 AS double precision)), 0) AS "Sum", AVG(CAST(0.1 AS double precision)) AS "Mean"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
