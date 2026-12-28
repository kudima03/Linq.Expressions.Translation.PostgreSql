using System.Numerics;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// The functions of PostgreSqlNumeric: the operands are named in the subquery v, and the
// value is rounded to 28 digits half away from zero, or fails the statement. That they
// yield the exact value rounded once is shown by the execution tests.
public sealed record NumericTests
{
    [Fact]
    public void RoundsASumOnce()
    {
        Expression query = Orders
            .Select(o => PostgreSqlNumeric.Round(o.Total + 1.5m))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT t0."Total" + 1.5 AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DividesExactly()
    {
        Expression query = Orders
            .Select(o => PostgreSqlNumeric.Divide(o.Total, o.Quantity))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT (
                        SELECT {Fitted("Divide", "q.r")}
                        FROM (SELECT DIV(v.x * 1e29, v.y) * 1e-29 AS r OFFSET 0) AS q
                    )
                    FROM (SELECT t0."Total" AS x, CAST(t0."Quantity" AS numeric) AS y OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesASquareRoot()
    {
        Expression query = Orders.Select(o => PostgreSqlNumeric.Sqrt(o.Total)).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Root("v.x")}
                    FROM (SELECT t0."Total" AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheSquareRootOfAnExactQuotient()
    {
        Expression query = Orders
            .Select(o => PostgreSqlNumeric.Sqrt(o.Total, 3m))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Root("DIV(v.x * 1e58, v.y) * 1e-58")}
                    FROM (SELECT t0."Total" AS x, 3. AS y OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A nullable result is compared as every nullable value is.
    [Fact]
    public void IsNullWhereAnOperandIs()
    {
        Expression query = Orders
            .Where(o => PostgreSqlNumeric.Divide(o.Discount, 3m) != o.Total)
            .Select(o => PostgreSqlNumeric.Round(o.Discount * 1.5m))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT t0."Discount" * 1.5 AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                WHERE (
                    SELECT (
                        SELECT {Fitted("Divide", "q.r")}
                        FROM (SELECT DIV(v.x * 1e29, v.y) * 1e-29 AS r OFFSET 0) AS q
                    )
                    FROM (SELECT t0."Discount" AS x, 3. AS y OFFSET 0) AS v
                ) IS DISTINCT FROM t0."Total"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The first approximation that decides the rounding, and a failure if none does.
    [Fact]
    public void DecidesARoundingByTwoApproximations()
    {
        Expression query = Orders.Select(o => PostgreSqlNumeric.Ln(o.Total)).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT CASE WHEN v.x IS NULL THEN NULL ELSE COALESCE({Decided(
                    "Ln",
                    "SELECT LN(v.x + 0e-50) AS a, 1e-45 AS e"
                )}, {Decided(
                    "Ln",
                    "SELECT LN(v.x + 0e-200) AS a, 1e-195 AS e"
                )}, {Undecided("Ln")}) END
                    FROM (SELECT t0."Total" AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void BoundsTheArgumentOfAnExponential()
    {
        Expression query = Orders.Select(o => PostgreSqlNumeric.Exp(o.Total)).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT CASE WHEN v.x IS NULL THEN NULL WHEN v.x > 66 THEN {Overflow(
                    "Exp"
                )} WHEN v.x < -67 THEN 0 ELSE COALESCE({Decided(
                    "Exp",
                    "SELECT EXP(v.x + 0e-50) AS a, 1e-45 AS e"
                )}, {Decided(
                    "Exp",
                    "SELECT EXP(v.x + 0e-200) AS a, 1e-195 AS e"
                )}, {Undecided("Exp")}) END
                    FROM (SELECT t0."Total" AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Every function parses and reads each operand in one place.
    public static TheoryData<Expression<Func<Order, decimal>>> Functions =>
        [
            o => PostgreSqlNumeric.Round(o.Total),
            o => PostgreSqlNumeric.Divide(o.Total, 3m),
            o => PostgreSqlNumeric.Sqrt(o.Total),
            o => PostgreSqlNumeric.Sqrt(o.Total, 3m),
            o => PostgreSqlNumeric.Exp(o.Total),
            o => PostgreSqlNumeric.Ln(o.Total),
            o => PostgreSqlNumeric.Log10(o.Total),
            o => PostgreSqlNumeric.Log(o.Total, 3m),
            o => PostgreSqlNumeric.Log(3m, o.Total),
            o => PostgreSqlNumeric.Power(o.Total, 3m),
            o => PostgreSqlNumeric.Power(3m, o.Total),
            o => PostgreSqlNumeric.Sin(o.Total),
            o => PostgreSqlNumeric.Cos(o.Total),
            o => PostgreSqlNumeric.Tan(o.Total),
            o => PostgreSqlNumeric.Asin(o.Total),
            o => PostgreSqlNumeric.Acos(o.Total),
            o => PostgreSqlNumeric.Atan(o.Total),
            o => PostgreSqlNumeric.Atan2(o.Total, 3m),
            o => PostgreSqlNumeric.Atan2(3m, o.Total),
        ];

    [Theory]
    [MemberData(nameof(Functions))]
    public void WritesAnOperandOnce(Expression<Func<Order, decimal>> function)
    {
        string sql = Sql.Valid(
            new PostgreSqlQuery(Orders.Select(function).Expression).TextValue
        );

        Assert.Equal(2, sql.Split("t0.\"Total\"").Length);
    }

    // The digits of pi / 2 in the statement, which no test on a server reads to the
    // last: those of Machin's formula, 4 (4 atan(1/5) - atan(1/239)) = pi.
    [Fact]
    public void HoldsTheDigitsOfPi()
    {
        BigInteger one = BigInteger.Pow(10, 260);
        BigInteger half = 2 * ((4 * Arc(5, one)) - Arc(239, one));
        string digits = "1." + half.ToString(null, null)[1..236];

        string sql = new PostgreSqlQuery(
            Orders.Select(o => PostgreSqlNumeric.Sin(o.Total)).Expression
        ).TextValue;

        Assert.Contains($" * {digits}, 200)", sql, StringComparison.Ordinal);
        Assert.Contains($" * {digits[..87]}, 50)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void GivesACountOfAGroupAColumnToRead()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => PostgreSqlNumeric.Round(g.Count()))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT CAST(CAST(COUNT(t0."CustomerId" IS NULL) AS integer) AS numeric) AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The rows of the group may hold no column as it is stored.
    [Fact]
    public void GivesACountOfComputedRowsAColumnToRead()
    {
        Expression query = Orders
            .Select(o => new { Double = o.Quantity * 2 })
            .GroupBy(o => o.Double > 4)
            .Select(g => PostgreSqlNumeric.Round(g.LongCount()))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT CAST(COUNT(t0."Quantity" IS NULL) AS numeric) AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                GROUP BY (t0."Quantity" * 2) > 4
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // PostgreSQL finds no computed key of GROUP BY in the subquery, but every row of the
    // group has the same: an aggregate of it is the key. In an aggregate it is the key of
    // the row.
    [Fact]
    public void ReadsAComputedKeyAsAnAggregate()
    {
        Expression query = Orders
            .GroupBy(o => o.Quantity * 2)
            .Select(g =>
                PostgreSqlNumeric.Round(
                    g.Key + g.Sum(o => PostgreSqlNumeric.Round(o.Total * g.Key))
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (
                        SELECT CAST(MIN(t0."Quantity" * 2) AS numeric) + COALESCE(SUM((
                            SELECT {Fitted("Round", "v.x")}
                            FROM (SELECT t0."Total" * CAST(t0."Quantity" * 2 AS numeric) AS x OFFSET 0) AS v
                        )), 0) AS x OFFSET 0
                    ) AS v
                )
                FROM "Order" AS t0
                GROUP BY t0."Quantity" * 2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The position of an element is computed for the group, not for its elements.
    [Fact]
    public void ReadsAnElementByAComputedKeyAndACount()
    {
        Expression query = Orders
            .GroupBy(o => o.Quantity % 3)
            .Select(g =>
                PostgreSqlNumeric.Round(
                    g.Select(o => o.Total).Order().ElementAtOrDefault(g.Count() - g.Key)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (
                        SELECT COALESCE((ARRAY_AGG(t0."Total" ORDER BY t0."Total"))[(CAST(COUNT(t0."Quantity" IS NULL) AS integer) - MIN(t0."Quantity" % 3)) + 1], 0) AS x OFFSET 0
                    ) AS v
                )
                FROM "Order" AS t0
                GROUP BY t0."Quantity" % 3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAComputedKeyWithoutAMinimumAsTheFirst()
    {
        Expression query = Orders
            .GroupBy(o => o.Id > 1 ? o.TrackingId : Guid.Empty)
            .Select(g => PostgreSqlNumeric.Round(g.Key == Guid.Empty ? 1m : 2m))
            .Expression;

        Assert.Contains(
            "(ARRAY_AGG(CASE WHEN t0.\"Id\" > 1",
            Sql.Valid(new PostgreSqlQuery(query).TextValue),
            StringComparison.Ordinal
        );
    }

    // What is computed in an operand is exact: neither the sum nor the products are
    // rounded to the places of a decimal, as they are outside of one.
    [Fact]
    public void ReadsASumOfRoundedValuesExactly()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                PostgreSqlNumeric.Round(
                    g.Sum(o => PostgreSqlNumeric.Round(o.Total)) * 1.5m
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (
                        SELECT COALESCE(SUM((
                            SELECT {Fitted("Round", "v.x")}
                            FROM (SELECT t0."Total" AS x OFFSET 0) AS v
                        )), 0) * 1.5 AS x OFFSET 0
                    ) AS v
                )
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // PostgreSQL would compute a window function written in the subquery over the one
    // row of it: the projection that holds it becomes a derived table.
    [Fact]
    public void ReadsAWindowFunctionFromADerivedTable()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                rows => rows.OrderBy(o => o.Id),
                null,
                (o, w) => new { o.Id, Number = w.RowNumber() }
            )
            .Select(o => PostgreSqlNumeric.Round(o.Number))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT CAST(t1."Number" AS numeric) AS x OFFSET 0) AS v
                )
                FROM (
                    SELECT t0."Id", ROW_NUMBER() OVER (ORDER BY t0."Id") AS "Number"
                    FROM "Order" AS t0
                ) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAnAggregateOfEveryRowFromASubquery()
    {
        Expression query = Orders
            .Select(o => PostgreSqlNumeric.Round(Orders.Sum(other => other.Total)))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT (SELECT COALESCE(SUM(t1."Total"), 0) FROM "Order" AS t1) AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void NeverEvaluatesAClosedFunction()
    {
        Expression query = Orders.Select(o => PostgreSqlNumeric.Round(1m)).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT (
                    SELECT {Fitted("Round", "v.x")}
                    FROM (SELECT 1. AS x OFFSET 0) AS v
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsAnOperandASubqueryCannotRead()
    {
        IQueryable<decimal>[] queries =
        [
            Trees.Over(
                Orders,
                null,
                null,
                null,
                (o, w) => PostgreSqlNumeric.Round(w.Rows.Sum(row => row.Total))
            ),
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => PostgreSqlNumeric.Round(g.Sum(o => 1m))),
        ];

        foreach (IQueryable<decimal> query in queries)
        {
            NotSupportedException thrown = Assert.Throws<NotSupportedException>(() =>
                new PostgreSqlQuery(query.Expression).TextValue
            );
            Assert.Contains(
                "'PostgreSqlNumeric.Round' of a window function",
                thrown.Message,
                StringComparison.Ordinal
            );
        }
    }

    private static BigInteger Arc(int inverse, BigInteger one)
    {
        BigInteger power = one / inverse;
        BigInteger sum = power;
        for (int odd = 3; !power.IsZero; odd += 2)
        {
            power = -power / (inverse * inverse);
            sum += power / odd;
        }
        return sum;
    }

    private static string Overflow(string function)
    {
        return $"CAST((SELECT '{function}: the value has more than 28 digits before its point.') AS numeric)";
    }

    private static string Undecided(string function)
    {
        return $"CAST((SELECT '{function}: 200 decimal places do not decide how the value is rounded.') AS numeric)";
    }

    private static string Rounded(string value)
    {
        return $"ROUND({value}, 29 - LENGTH(CAST(TRUNC(ABS({value})) * 10 AS text)))";
    }

    private static string Fitted(string function, string value)
    {
        return $"CASE WHEN ABS({value}) >= 9999999999999999999999999999.5 THEN {Overflow(function)} ELSE TRIM_SCALE({Rounded(value)}) END";
    }

    private static string Decided(string function, string approximation)
    {
        return $"(SELECT CASE WHEN {Rounded("w.a - w.e")} = {Rounded("w.a + w.e")} THEN {Fitted(function, "w.a")} END FROM ({approximation} OFFSET 0) AS w)";
    }

    private static string Root(string radicand)
    {
        return $"(SELECT {Fitted("Sqrt", "q.r")} FROM (SELECT r.r - CASE WHEN r.r * r.r > r.x THEN 1e-29 ELSE 0 END AS r FROM (SELECT q.x, ROUND(SQRT(q.x + 0e-32), 29) AS r FROM (SELECT {radicand} AS x OFFSET 0) AS q OFFSET 0) AS r OFFSET 0) AS q)";
    }
}
