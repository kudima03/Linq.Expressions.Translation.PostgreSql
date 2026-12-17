namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// The right operand of && or || that failed to evaluate is reached through CASE,
// which PostgreSQL evaluates in order. It promises no order for AND and OR: it reads
// the conjuncts of a WHERE, of a HAVING and of a join apart, those of NOT (a OR b) as
// well, and one that reads no column of its query before any row, so the operand
// would fail the statement though no row reaches it.
public sealed record DeferredPredicateTests
{
    [Fact]
    public void GuardsFailingOperandOfConjunctionInAFilter()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Id < 0 && (one / zero) > 0)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandOfDisjunctionInAFilter()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Id > 0 || (one / zero) > 0)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" > 0 THEN TRUE ELSE ((SELECT 1) / 0) > 0 END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // All is NOT EXISTS of the rows that fail the predicate: NOT (a OR b).
    [Fact]
    public void GuardsFailingOperandOfNegatedDisjunction()
    {
        int one = 1;
        int zero = 0;

        Expression query = Customers
            .Where(c => Orders.All(o => o.Id > 0 || (one / zero) > c.Id))
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "Order" AS t1
                    WHERE NOT CASE WHEN t1."Id" > 0 THEN TRUE ELSE ((SELECT 1) / 0) > t0."Id" END
                )
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The conjuncts before the failing one guard it, and so does the filter before.
    [Fact]
    public void GuardsFailingOperandAfterEarlierConjuncts()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.IsPaid)
            .Where(o => o.Quantity > 1 && o.Id < 0 && (one / zero) > 0)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."IsPaid" THEN CASE WHEN (t0."Quantity" > 1) AND (t0."Id" < 0) THEN ((SELECT 1) / 0) > 0 ELSE FALSE END ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsOnlyTheConnectiveThatHoldsTheFailingOperand()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => ((o.Id < 0 && (one / zero) > 0) || o.IsPaid) && o.Quantity > 1)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE (CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END OR t0."IsPaid") AND (t0."Quantity" > 1)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandOfGroupFilter()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Where(g => g.Key < 0 && (one / zero) > 0)
            .Select(g => g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                HAVING CASE WHEN t0."CustomerId" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandOfJoinCondition()
    {
        int one = 1;
        int zero = 0;

        Expression query = Customers
            .SelectMany(
                c =>
                    Orders.Where(o =>
                        o.CustomerId == c.Id && o.Id < 0 && (one / zero) > 0
                    ),
                (c, o) => new { c.Id, Order = o.Id }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t1."Id" AS "Order"
                FROM "Customer" AS t0
                INNER JOIN "Order" AS t1 ON CASE WHEN (t1."CustomerId" = t0."Id") AND (t1."Id" < 0) THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandOfCorrelatedSubquery()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Count = Customers.Count(c => c.Id < 0 && (one / zero) > o.Id),
                Any = Customers.Any(c => c.Id < 0 && (one / zero) > o.Id),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Customer" AS t1
                    WHERE CASE WHEN t1."Id" < 0 THEN ((SELECT 1) / 0) > t0."Id" ELSE FALSE END
                ) AS "Count", EXISTS (
                    SELECT 1
                    FROM "Customer" AS t2
                    WHERE CASE WHEN t2."Id" < 0 THEN ((SELECT 1) / 0) > t0."Id" ELSE FALSE END
                ) AS "Any"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandInTheFilterOfAnAggregate()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(x => x.Id < 0 && (one / zero) > 0),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", CAST(COUNT(*) FILTER (WHERE CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END) AS integer) AS "Count"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A subquery that reads no column of the query is computed before any row, and
    // its failing predicate with it.
    [Fact]
    public void GuardsOperandThatHoldsFailingSubquery()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Id < 0 && Customers.Count(c => (one / zero) > c.Id) > 0)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" < 0 THEN (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Customer" AS t1
                    WHERE ((SELECT 1) / 0) > t1."Id"
                ) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsFailingOperandReadThroughCoalesce()
    {
        DateOnly? none = null;
        int day = 30;

        Expression query = Orders
            .Where(o => o.Id < 0 && (none ?? new DateOnly(2024, 2, day)) > o.ShippedOn)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" < 0 THEN COALESCE(COALESCE(NULL, MAKE_DATE(CASE WHEN ((SELECT 2024) >= 1) AND ((SELECT 2024) <= 9999) THEN (SELECT 2024) ELSE 0 END, 2, 30)) > t0."ShippedOn", FALSE) ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GuardsOperandThatHoldsTwoFailingOperations()
    {
        int one = 1;
        int two = 2;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Id < 0 && (one / zero) > (two / zero))
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > ((SELECT 2) / 0) ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesConnectiveWithoutFailingOperandAsItIs()
    {
        int one = 1;
        int two = 2;

        Expression query = Orders
            .Where(o => (o.Id < 0 && (one / two) > 0) || o.IsPaid)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE ((t0."Id" < 0) AND FALSE) OR t0."IsPaid"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
