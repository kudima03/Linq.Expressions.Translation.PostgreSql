namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

/// <summary>
/// A numeric has the places it is computed with, zeros included, and a client reads no
/// more digits than a System.Decimal holds. What the statement computes with stays
/// exact; a value of more places is fitted to a decimal, and one padded with zeros
/// trimmed, where it leaves the statement.
/// </summary>
public sealed record DecimalResultTests
{
    [Fact]
    public void FitsAProductOfTwoColumns()
    {
        Expression query = Orders.Select(o => o.Total * o.Discount).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t0."Total" * t0."Discount" AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsTheSumOfProductsOfColumns()
    {
        Expression query = Orders.Executed(q => q.Sum(o => o.Total * o.Total));

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(COALESCE(SUM(t0."Total" * t0."Total"), 0), 29 - LENGTH(CAST(TRUNC(ABS(COALESCE(SUM(t0."Total" * t0."Total"), 0)) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesAProductOfAColumnAndAConstantOfNinePlaces()
    {
        Expression query = Orders.Select(o => o.Total * 1.123456789m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Total" * 1.123456789
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAColumnAndAConstantOfMorePlaces()
    {
        Expression query = Orders.Select(o => o.Total * 1.1234567891m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t0."Total" * 1.1234567891 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesAProductOfAColumnAndAnInteger()
    {
        Expression query = Orders.Select(o => o.Total * o.Quantity).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Total" * CAST(t0."Quantity" AS numeric)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Only what leaves the statement is fitted.
    [Fact]
    public void LeavesWhatTheStatementComputesWithExact()
    {
        Expression query = Orders
            .Where(o =>
                Math.Round(o.Total, 2, MidpointRounding.AwayFromZero) * o.Total > 1m
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE (ROUND(t0."Total", 2) * t0."Total") > 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A text of 100.00m rounded to cents is 100.00 in .NET.
    [Fact]
    public void KeepsTheZerosOfARoundedValueInAText()
    {
        Expression query = Orders
            .Select(o => Math.Round(o.Total, 2, MidpointRounding.AwayFromZero).ToString())
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(ROUND(t0."Total", 2) AS text)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TrimsARoundedValueReadFromADerivedTable()
    {
        Expression query = Orders
            .Select(o => Math.Round(o.Total, 2, MidpointRounding.AwayFromZero))
            .Take(3)
            .Where(x => x > 1m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(t1."Value")
                FROM (SELECT ROUND(t0."Total", 2) AS "Value" FROM "Order" AS t0 LIMIT 3) AS t1
                WHERE t1."Value" > 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsEachSideOfASetOperationByItself()
    {
        Expression query = Orders
            .Select(o => o.Total * o.Total)
            .Union(
                Orders.Select(o => Math.Round(o.Total, 2, MidpointRounding.AwayFromZero))
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t0."Total" * t0."Total" AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                UNION
                SELECT TRIM_SCALE(ROUND(t1."Total", 2))
                FROM "Order" AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // SELECT DISTINCT is ordered by the values it selects.
    [Fact]
    public void OrdersDistinctValuesByWhatIsRead()
    {
        Expression query = Orders
            .Select(o => Math.Round(o.Total, 2, MidpointRounding.AwayFromZero))
            .OrderBy(x => x)
            .Distinct()
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DISTINCT TRIM_SCALE(ROUND(t0."Total", 2))
                FROM "Order" AS t0
                ORDER BY TRIM_SCALE(ROUND(t0."Total", 2))
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TrimsTheRoundedValuesOfAnArray()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                null,
                null,
                (o, w) =>
                    w
                        .Rows.Select(r =>
                            Math.Round(r.Total, 2, MidpointRounding.AwayFromZero)
                        )
                        .ToArray()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT ARRAY_AGG(TRIM_SCALE(ROUND(t0."Total", 2))) OVER ()
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAQuotientOfAnotherRow()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                rows => rows.OrderBy(r => r.Id),
                null,
                (o, w) => PostgreSqlWindows.Lag(w, r => r.Total / 3m, 1, 0m) * 1.5m
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(LAG((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 1, 0.) OVER (ORDER BY t0."Id") * 1.5, 29 - LENGTH(CAST(TRUNC(ABS(LAG((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 1, 0.) OVER (ORDER BY t0."Id") * 1.5) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // PostgreSQL finds no computed key of GROUP BY in a subquery.
    [Fact]
    public void WritesAProductThatIsAGroupKeyTwice()
    {
        Expression query = Orders
            .GroupBy(o => o.Total * o.Total)
            .Select(g => g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(t0."Total" * t0."Total", 29 - LENGTH(CAST(TRUNC(ABS(t0."Total" * t0."Total") / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY t0."Total" * t0."Total"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
