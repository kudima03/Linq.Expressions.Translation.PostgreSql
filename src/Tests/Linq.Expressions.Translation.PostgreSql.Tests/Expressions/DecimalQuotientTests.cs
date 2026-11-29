namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A decimal quotient is rounded to the places of a System.Decimal, which reads it
// twice. #158: written twice, a quotient of a quotient doubled the statement at
// every level. A value of the row is named in a subquery (v.q) and written once; an
// aggregate, a window function and a key of GROUP BY that is not a column cannot be
// read from a subquery, so a quotient of them is still written twice. #162: the
// subquery is closed with OFFSET 0, without which PostgreSQL pulls it up, writes
// its expression for every v.q and plans a quotient of a quotient twice at every
// level.
public sealed record DecimalQuotientTests
{
    [Fact]
    public void WritesTheDividendOfAQuotientOfAQuotientOnce()
    {
        Expression query = Orders.Select(o => o.Total / 3m / 7m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 30) / 7 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WritesTheDivisorOfAQuotientByAQuotientOnce()
    {
        Expression query = Orders.Select(o => o.Total / (o.Total / 3m)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Written twice, thirty quotients nested in each other were 2^30 copies of the
    // innermost one, and the statement was never written.
    [Fact]
    public void WritesThirtyQuotientsNestedInEachOtherOnceEach()
    {
        ParameterExpression order = Expression.Parameter(typeof(Order), "o");
        Expression quotient = Expression.Property(order, nameof(Order.Total));
        string expected = "t0.\"Total\"";
        for (int level = 0; level < 30; level++)
        {
            quotient = Expression.Divide(quotient, Expression.Constant(3m));
            expected =
                "(SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND("
                + expected
                + ", 30) / 3 AS q OFFSET 0) AS v)";
        }
        Expression query = Orders
            .Select(Expression.Lambda<Func<Order, decimal>>(quotient, order))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT {expected}
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A key that is a column is found by PostgreSQL in a subquery.
    [Fact]
    public void NamesAQuotientOfAGroupKeyThatIsAColumn()
    {
        Expression query = Orders
            .GroupBy(o => o.Total)
            .Select(g => g.Key / 3m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                GROUP BY t0."Total"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A key that is an expression is not: subquery uses ungrouped column "t0.Total"
    // from outer query.
    [Fact]
    public void WritesAQuotientOfAComputedGroupKeyTwice()
    {
        Expression query = Orders
            .GroupBy(o => o.Total + o.Quantity)
            .Select(g => g.Key / 3m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(ROUND(t0."Total" + CAST(t0."Quantity" AS numeric), 30) / 3, 29 - LENGTH(CAST(TRUNC(ABS(ROUND(t0."Total" + CAST(t0."Quantity" AS numeric), 30) / 3) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY t0."Total" + CAST(t0."Quantity" AS numeric)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The key read after it was projected is the same key.
    [Fact]
    public void WritesAQuotientOfAProjectedComputedGroupKeyTwice()
    {
        Expression query = Orders
            .GroupBy(o => o.Total + o.Quantity)
            .Select(g => g.Key)
            .Where(k => k / 3m > 1m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Total" + CAST(t0."Quantity" AS numeric)
                FROM "Order" AS t0
                GROUP BY t0."Total" + CAST(t0."Quantity" AS numeric)
                HAVING TRIM_SCALE(ROUND(ROUND(t0."Total" + CAST(t0."Quantity" AS numeric), 30) / 3, 29 - LENGTH(CAST(TRUNC(ABS(ROUND(t0."Total" + CAST(t0."Quantity" AS numeric), 30) / 3) / 0.79228162514264337593543950335) AS text)))) > 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A quotient the rows are grouped by is a key that is not a column: named where
    // it is computed of the row, it is read as it is where it is divided again.
    [Fact]
    public void WritesAQuotientOfAGroupKeyThatIsAQuotientTwice()
    {
        Expression query = Orders
            .GroupBy(o => o.Total / 3m)
            .Select(g => g.Key / 7m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(ROUND((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 30) / 7, 29 - LENGTH(CAST(TRUNC(ABS(ROUND((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 30) / 7) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
