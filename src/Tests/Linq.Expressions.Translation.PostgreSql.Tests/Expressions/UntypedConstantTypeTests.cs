namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// #177: a NULL is of no type and a text literal is of none either until PostgreSQL
// resolves it. A NULL read by another query (a column of a derived table, of a
// lateral one, of a subquery an IN reads, the first side of a set operation) is
// taken for a text there, and ARRAY_AGG or LEAD, which take their type from their
// argument, find none for an untyped NULL or text. There it is written with the
// type of its expression.
public sealed record UntypedConstantTypeTests
{
    // ARRAY_AGG takes its type from its argument: a text literal is of none.
    [Fact]
    public void JoinsTheDistinctValuesOfATextConstantAsText()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                string.Join(",", g.OrderBy(o => o.Id).Select(o => "x").Distinct())
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT ARRAY_TO_STRING(ARRAY(
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(CAST('x' AS text) ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i)
                ), ',', '')
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeadsATextConstantAsText()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                rows => rows.OrderBy(o => o.Id),
                null,
                (o, w) =>
                    new
                    {
                        Next = w.Lead(x => "a", 1, null),
                        Previous = w.Lag(x => "a", 1, "b"),
                    }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LEAD(CAST('a' AS text), 1) OVER (ORDER BY t0."Id") AS "Next",
                LAG(CAST('a' AS text), 1, 'b') OVER (ORDER BY t0."Id") AS "Previous"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsACharConstantAsTheFirstOfAGroupAsText()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.OrderBy(o => o.Id).Select(o => 'c').First())
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (ARRAY_AGG(CAST('c' AS text) ORDER BY t0."Id"))[1]
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsANullConstantAsTheLastOfAGroupAsItsType()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.OrderBy(o => o.Id).Select(o => (bool?)null).LastOrDefault())
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (ARRAY_AGG(CAST(NULL AS boolean) ORDER BY t0."Id" DESC))[1]
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FindsAValueAmongNullConstantsOfItsType()
    {
        Expression query = Orders
            .Select(o => Orders.Select(x => (int?)null).Contains(o.Quantity))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(t0."Quantity" IN (SELECT CAST(NULL AS integer) FROM "Order" AS t1), FALSE)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesANullConstantColumnOfADistinctQuery()
    {
        Expression query = Orders
            .Select(o => new { N = (int?)null, o.Id })
            .Distinct()
            .OrderBy(x => x.Id)
            .Skip(1)
            .Select(x => x.N + 1)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."N" + 1
                FROM (SELECT DISTINCT CAST(NULL AS integer) AS "N", t0."Id" FROM "Order" AS t0) AS t1
                ORDER BY t1."Id"
                OFFSET 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesADistinctNullConstant()
    {
        Expression query = Orders
            .Select(o => (int?)null)
            .Distinct()
            .Select(x => x + 1)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Value" + 1
                FROM (SELECT DISTINCT CAST(NULL AS integer) AS "Value" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesANullConstantColumnOfALateralQuery()
    {
        Expression query = Customers
            .SelectMany(c =>
                Orders
                    .Where(o => o.CustomerId == c.Id)
                    .Select(o => new { N = (int?)null, o.Id })
                    .Take(1)
            )
            .Select(x => x.N + 1)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."N" + 1
                FROM "Customer" AS t0
                CROSS JOIN LATERAL (
                    SELECT CAST(NULL AS integer) AS "N", t1."Id"
                    FROM "Order" AS t1
                    WHERE t1."CustomerId" = t0."Id"
                    LIMIT 1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesANullConstantColumnOfAJoinedGroup()
    {
        Expression query = Customers
            .GroupJoin(
                Orders.Select(o => new { o.CustomerId, N = (int?)null }).Distinct(),
                c => c.Id,
                x => x.CustomerId,
                (c, xs) => xs.Sum(x => x.N)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (
                    SELECT CAST(COALESCE(SUM(t2."N"), 0) AS integer)
                    FROM (SELECT DISTINCT t1."CustomerId", CAST(NULL AS integer) AS "N" FROM "Order" AS t1) AS t2
                    WHERE t2."CustomerId" = t0."Id"
                )
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesTheNullConstantsOfConcatenatedQueriesOnTheFirstSide()
    {
        Expression query = Orders
            .Select(o => new { N = (decimal?)null, o.Id })
            .Concat(Orders.Select(o => new { N = (decimal?)null, o.Id }))
            .Select(x => x.N + 1m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."N" + 1
                FROM (
                    SELECT CAST(NULL AS numeric) AS "N", t0."Id" FROM "Order" AS t0
                    UNION ALL
                    SELECT NULL AS "N", t1."Id" FROM "Order" AS t1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TypesTheNullConstantsOfConcatenatedPagedQueries()
    {
        Expression query = Orders
            .Select(o => (int?)null)
            .Take(3)
            .Concat(Orders.Select(o => (int?)null).Take(2))
            .Select(x => x * 2)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."Value" * 2
                FROM (
                    (SELECT CAST(NULL AS integer) AS "Value" FROM "Order" AS t0 LIMIT 3)
                    UNION ALL
                    (SELECT NULL FROM "Order" AS t1 LIMIT 2)
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesANullConstantOfAUnionBesideAColumn()
    {
        Expression query = Orders
            .Select(o => new { N = (int?)null, o.Id })
            .Union(Orders.Select(o => new { N = (int?)o.Quantity, o.Id }))
            .Select(x => x.N + 1)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."N" + 1
                FROM (
                    SELECT NULL AS "N", t0."Id" FROM "Order" AS t0
                    UNION
                    SELECT t1."Quantity" AS "N", t1."Id" FROM "Order" AS t1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void SubtractsNullGroupKeysAsTheirType()
    {
        Expression query = Orders
            .GroupBy(o => (int?)null)
            .Select(g => g.Key - g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(NULL AS integer) - NULL
                FROM "Order" AS t0
                GROUP BY CAST(1 AS integer)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A text literal is a text wherever it is not the argument of a polymorphic function.
    [Fact]
    public void LeavesATextConstantColumnOfADerivedQuery()
    {
        Expression query = Orders
            .Select(o => new { T = "a", o.Id })
            .Take(3)
            .Select(x => x.T + "b")
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT 'a' || 'b'
                FROM "Order" AS t0
                LIMIT 3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
