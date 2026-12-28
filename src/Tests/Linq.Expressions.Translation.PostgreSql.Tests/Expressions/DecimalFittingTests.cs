namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// #159: a quotient and an average have the places of a System.Decimal, 28 less
// those the whole part takes, so a sum, a difference or a product of one has more
// places or digits than a decimal holds: .NET rounds it, and Npgsql refuses to read
// the exact numeric (OverflowException). What is computed from a quotient or an
// average is therefore rounded to a decimal as they are, while arithmetic on other
// decimals stays exact.
public sealed record DecimalFittingTests
{
    [Fact]
    public void FitsAProductOfAQuotient()
    {
        Expression query = Orders.Select(o => o.Total / 3m * 1.5m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) * 1.5 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsASumWithAQuotient()
    {
        Expression query = Orders.Select(o => 100m + (o.Total / 3m)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT 100 + (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsADifferenceOfAQuotient()
    {
        Expression query = Orders.Select(o => (o.Total / 3m) - o.Total).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) - t0."Total" AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A quotient that was rounded has the places it was rounded to.
    [Fact]
    public void LeavesAProductOfARoundedQuotientExact()
    {
        Expression query = Orders
            .Select(o => Math.Round(o.Total / 3m, 2) * o.Quantity)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(CASE WHEN (ABS(((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) * 100) - TRUNC((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) * 100)) = 0.5) AND (MOD(TRUNC((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) * 100), 2) = 0) THEN TRUNC((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 2) ELSE ROUND((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 2) END * CAST(t0."Quantity" AS numeric))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfANegatedQuotient()
    {
        Expression query = Orders.Select(o => -(o.Total / 3m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT -(SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheAbsoluteValueOfAQuotient()
    {
        Expression query = Orders.Select(o => Math.Abs(o.Total / 3m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ABS((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheGreaterOfAQuotientAndAConstant()
    {
        Expression query = Orders.Select(o => Math.Max(o.Total / 3m, 1m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT GREATEST((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 1) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAConditionalThatIsAQuotient()
    {
        Expression query = Orders
            .Select(o => (o.IsPaid ? o.Total / 3m : 1m) * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT CASE WHEN t0."IsPaid" THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) ELSE 1 END * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAConditionalThatIsAQuotientOtherwise()
    {
        Expression query = Orders
            .Select(o => (o.IsPaid ? 1m : o.Total / 3m) * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT CASE WHEN t0."IsPaid" THEN 1 ELSE (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) END * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAConditionalOneOfWhoseBranchesIsAQuotient()
    {
        Expression query = Orders
            .Select(o =>
                (
                    o.IsPaid ? o.Total / 3m
                    : o.Quantity > 1 ? 1m
                    : 2m
                ) * 2m
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT CASE WHEN t0."IsPaid" THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) WHEN t0."Quantity" > 1 THEN 1 ELSE 2 END * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheLesserOfAQuotientAndAConstant()
    {
        Expression query = Orders.Select(o => Math.Min(o.Total / 3m, 1m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT LEAST((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v), 1) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A remainder has the places of its operands.
    [Fact]
    public void FitsAProductOfTheRemainderOfAQuotient()
    {
        Expression query = Orders.Select(o => o.Total / 3m % 0.7m * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) % 0.7) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheRemainderByAQuotient()
    {
        Expression query = Orders.Select(o => 10m % (o.Total / 3m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (10 % (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfACoalescedQuotient()
    {
        Expression query = Orders.Select(o => ((o.Discount / 3m) ?? 1m) * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT COALESCE((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Discount", 30) / 3 AS q OFFSET 0) AS v), 1) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheValueOfANullableQuotient()
    {
        Expression query = Orders.Select(o => (o.Discount / 3m)!.Value * 2m).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Discount", 30) / 3 AS q OFFSET 0) AS v) * 2 AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The sum is an aggregate, which no subquery names: it is written twice.
    [Fact]
    public void FitsTheSumOfQuotients()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Sum(o => o.Total / 3m))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(COALESCE(SUM((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)), 0), 29 - LENGTH(CAST(TRUNC(ABS(COALESCE(SUM((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)), 0)) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // MAX of quotients is one of them.
    [Fact]
    public void FitsASumWithTheGreatestQuotient()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Max(o => o.Total / 3m) + 10m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND(MAX((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)) + 10, 29 - LENGTH(CAST(TRUNC(ABS(MAX((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v)) + 10) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfTheFirstQuotientOfAGroup()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.OrderBy(o => o.Id).Select(o => o.Total / 3m).First() * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TRIM_SCALE(ROUND((ARRAY_AGG((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) ORDER BY t0."Id"))[1] * 2, 29 - LENGTH(CAST(TRUNC(ABS((ARRAY_AGG((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) ORDER BY t0."Id"))[1] * 2) / 0.79228162514264337593543950335) AS text))))
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A column of a derived table has the places of the value it exposes.
    [Fact]
    public void FitsAProductOfAQuotientReadFromADerivedTable()
    {
        Expression query = Orders
            .Select(o => o.Total / 3m)
            .Distinct()
            .Select(x => x * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t1."Value" * 2 AS q OFFSET 0) AS v)
                FROM (SELECT DISTINCT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) AS "Value" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesAProductOfAColumnReadFromADerivedTableExact()
    {
        Expression query = Orders
            .Select(o => o.Total)
            .Distinct()
            .Select(x => x * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Total" * 2
                FROM (SELECT DISTINCT t0."Total" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A column of a set operation has them when it has on either side.
    [Fact]
    public void FitsAProductOfAQuotientOnTheLeftOfASetOperation()
    {
        Expression query = Orders
            .Select(o => o.Total / 3m)
            .Concat(Orders.Select(o => o.Total))
            .Select(x => x * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t2."Value" * 2 AS q OFFSET 0) AS v)
                FROM (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) AS "Value" FROM "Order" AS t0 UNION ALL SELECT t1."Total" FROM "Order" AS t1) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAQuotientOnTheRightOfASetOperation()
    {
        Expression query = Orders
            .Select(o => o.Total)
            .Concat(Orders.Select(o => o.Total / 3m))
            .Select(x => x * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT t2."Total" * 2 AS q OFFSET 0) AS v)
                FROM (SELECT t0."Total" FROM "Order" AS t0 UNION ALL SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t1."Total", 30) / 3 AS q OFFSET 0) AS v) FROM "Order" AS t1) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsAProductOfAQuotientReadThroughALeftJoin()
    {
        Expression query = Orders
            .Select(o => o.Total / 3m)
            .DefaultIfEmpty()
            .Select(x => x * 2m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT COALESCE(t1."Value", 0) * 2 AS q OFFSET 0) AS v)
                FROM (SELECT 1) AS t2
                LEFT JOIN (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t0."Total", 30) / 3 AS q OFFSET 0) AS v) AS "Value" FROM "Order" AS t0) AS t1 ON TRUE
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FitsASumWithASubqueryOfQuotients()
    {
        Expression query = Customers
            .Select(c =>
                Orders.Where(o => o.CustomerId == c.Id).Sum(o => o.Total / 3m) + 100m
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (SELECT TRIM_SCALE(ROUND(COALESCE(SUM((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t1."Total", 30) / 3 AS q OFFSET 0) AS v)), 0), 29 - LENGTH(CAST(TRUNC(ABS(COALESCE(SUM((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(t1."Total", 30) / 3 AS q OFFSET 0) AS v)), 0)) / 0.79228162514264337593543950335) AS text)))) FROM "Order" AS t1 WHERE t1."CustomerId" = t0."Id") + 100 AS q OFFSET 0) AS v)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesASumWithASubqueryOfColumnsExact()
    {
        Expression query = Customers
            .Select(c => Orders.Where(o => o.CustomerId == c.Id).Sum(o => o.Total) + 100m)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT COALESCE(SUM(t1."Total"), 0) FROM "Order" AS t1 WHERE t1."CustomerId" = t0."Id") + 100
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
