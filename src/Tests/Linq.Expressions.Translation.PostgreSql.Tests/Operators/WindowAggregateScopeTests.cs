namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

// An aggregate over the rows a projection reads is a window over them only in the
// projection itself. In a lambda of a subquery, of an aggregate of a group or of a
// window function, and in a separator STRING_AGG takes, it would be a window function
// where PostgreSQL allows none, or one over the rows of the subquery: there it is a
// subquery of its own.
public sealed record WindowAggregateScopeTests
{
    [Fact]
    public void CountsWithAPredicateThatAggregatesTheRowsProjected()
    {
        Expression query = Orders
            .Select(o => new { o.Id, N = Customers.Count(c => c.Id > Orders.Count()) })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Customer" AS t1
                    WHERE t1."Id" > (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    )
                ) AS "N"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void SumsASelectorThatAggregatesTheRowsProjected()
    {
        Expression query = Orders
            .Select(o => new { o.Id, N = Customers.Sum(c => Orders.Count()) })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT CAST(COALESCE(SUM((
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    )), 0) AS integer)
                    FROM "Customer" AS t1
                ) AS "N"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // ORDER BY takes a window function, which would count the rows of the subquery
    // instead of the rows projected.
    [Fact]
    public void TakesTheLeastByAKeyThatAggregatesTheRowsProjected()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Nearest = Customers
                    .Select(c => c.Id)
                    .MinBy(id => Math.Abs(id - Orders.Count())),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT t1."Id"
                    FROM "Customer" AS t1
                    ORDER BY ABS(t1."Id" - (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    ))
                    LIMIT 1
                ) AS "Nearest"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void QuantifiesWithAPredicateThatAggregatesTheRowsProjected()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Any = Customers.Any(c => c.Id == Orders.Count()),
                All = Customers.All(c => c.Id <= Orders.Count()),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", EXISTS (
                    SELECT 1
                    FROM "Customer" AS t1
                    WHERE t1."Id" = (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    )
                ) AS "Any", NOT EXISTS (
                    SELECT 1
                    FROM "Customer" AS t3
                    WHERE NOT (t3."Id" <= (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t4
                    ))
                ) AS "All"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheFirstWithAPredicateThatAggregatesTheRowsProjected()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                First = Customers
                    .OrderBy(c => c.Id)
                    .Select(c => c.Id)
                    .First(id => id * 2 > Orders.Count()),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT t1."Id"
                    FROM "Customer" AS t1
                    WHERE (t1."Id" * 2) > (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    )
                    ORDER BY t1."Id"
                    LIMIT 1
                ) AS "First"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The aggregate stays a window over the rows projected; the one in its lambda
    // is the subquery.
    [Fact]
    public void AggregatesTheRowsProjectedInTheLambdasOfAWindowAggregate()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Later = Orders.Count(x => x.Id > Orders.Count() / 2),
                Scaled = Orders.Sum(x => x.Quantity * Orders.Count()),
                Greatest = Orders.Where(x => x.Id > Orders.Count() / 2).Max(x => x.Id),
                Least = Orders.Select(x => x.Id - Orders.Count()).Min(),
                Any = Orders.Any(x => x.Id > Orders.Count()),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) FILTER (WHERE t0."Id" > ((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                ) / 2)) OVER () AS integer) AS "Later", CAST(COALESCE(SUM(t0."Quantity" * (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                )) OVER (), 0) AS integer) AS "Scaled", MAX(t0."Id") FILTER (WHERE t0."Id" > ((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t3
                ) / 2)) OVER () AS "Greatest", MIN(t0."Id" - (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t4
                )) OVER () AS "Least", COALESCE(BOOL_OR(t0."Id" > (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t5
                )) OVER (), FALSE) AS "Any"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesTheRowsProjectedInASelectorOfTheSameRows()
    {
        Expression query = Customers
            .Select(c => new { c.Id, Most = Customers.Max(x => Customers.Count()) })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", MAX((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Customer" AS t1
                )) OVER () AS "Most"
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesTheGroupsProjectedInTheLambdasOfAGroupAggregate()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Sum = g.Sum(x => Orders.GroupBy(o => o.CustomerId).Count()),
                Count = g.Count(x => x.Id > Orders.GroupBy(o => o.CustomerId).Count()),
                Greatest = g.Where(x => x.Id > Orders.GroupBy(o => o.CustomerId).Count())
                    .Max(x => (int?)x.Id),
                First = g.OrderBy(x => x.Id - Orders.GroupBy(o => o.CustomerId).Count())
                    .Select(x => x.Id)
                    .First(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", CAST(COALESCE(SUM((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM (
                        SELECT t1."CustomerId"
                        FROM "Order" AS t1
                        GROUP BY t1."CustomerId"
                    ) AS t2
                )), 0) AS integer) AS "Sum", CAST(COUNT(*) FILTER (WHERE t0."Id" > (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM (
                        SELECT t3."CustomerId"
                        FROM "Order" AS t3
                        GROUP BY t3."CustomerId"
                    ) AS t4
                )) AS integer) AS "Count", MAX(t0."Id") FILTER (WHERE t0."Id" > (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM (
                        SELECT t5."CustomerId"
                        FROM "Order" AS t5
                        GROUP BY t5."CustomerId"
                    ) AS t6
                )) AS "Greatest", (ARRAY_AGG(t0."Id" ORDER BY t0."Id" - (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM (
                        SELECT t7."CustomerId"
                        FROM "Order" AS t7
                        GROUP BY t7."CustomerId"
                    ) AS t8
                )))[1] AS "First"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsTheWindowOverTheGroupsBesideAGroupAggregate()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Share = g.Count() * 100 / Orders.GroupBy(o => o.CustomerId).Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", (CAST(COUNT(*) AS integer) * 100) / CAST(COUNT(*) OVER () AS integer) AS "Share"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesTheGroupsProjectedInTheSeparatorOfAGroup()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Numbers = string.Join(
                    Orders.GroupBy(o => o.CustomerId).Count().ToString(),
                    g.OrderBy(x => x.Id).Select(x => x.Number)
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", COALESCE(STRING_AGG(t0."Number", CAST((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM (
                        SELECT t1."CustomerId"
                        FROM "Order" AS t1
                        GROUP BY t1."CustomerId"
                    ) AS t2
                ) AS text) ORDER BY t0."Id"), '') AS "Numbers"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesTheRowsProjectedInTheSeparatorOfASubquery()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Regions = string.Join(
                    Orders.Count().ToString(),
                    Customers.OrderBy(c => c.Id).Select(c => c.Region)
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT COALESCE(STRING_AGG(t2."Region", CAST((
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t1
                    ) AS text) ORDER BY t2."Id"), '')
                    FROM "Customer" AS t2
                ) AS "Regions"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AggregatesTheRowsProjectedInTheSeparatorOfAnArray()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Written = string.Join(
                    Orders.Count().ToString(),
                    new[] { o.Number, o.Note }
                ),
                Column = string.Join(Orders.Count().ToString(), o.Tags),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t0."Number" || CAST((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                ) AS text) || COALESCE(t0."Note", '') AS "Written", ARRAY_TO_STRING(t0."Tags", CAST((
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                ) AS text), '') AS "Column"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsWithAPredicateThatAggregatesTheRowsOfAnOver()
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
                        o.Id,
                        All = Orders.Count(),
                        Beyond = Customers.Count(c => c.Id > Orders.Count()),
                    }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "All", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Customer" AS t1
                    WHERE t1."Id" > (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Order" AS t2
                    )
                ) AS "Beyond"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsAJoinedGroupWithAPredicateThatAggregatesTheRowsProjected()
    {
        Expression query = Customers
            .GroupJoin(Orders, c => c.Id, o => o.CustomerId, (c, os) => new { c, os })
            .Select(x => new
            {
                x.c.Id,
                Later = x.os.Count(o =>
                    o.Id
                    > Customers
                        .GroupJoin(
                            Orders,
                            c => c.Id,
                            o => o.CustomerId,
                            (c, os) => new { c, os }
                        )
                        .Count()
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE (t1."CustomerId" = t0."Id") AND (t1."Id" > (
                        SELECT CAST(COUNT(*) AS integer)
                        FROM "Customer" AS t2
                    ))
                ) AS "Later"
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
