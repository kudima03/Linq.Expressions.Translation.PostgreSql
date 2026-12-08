namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// Math.Max and Math.Min of floating-point values are NaN when one of them is, where
// LEAST ignores a NaN, and take 0 for greater than -0, where GREATEST and LEAST
// return the first of the two. Math.Clamp fails between inverted bounds.
public sealed record FloatingExtremeTests
{
    [Fact]
    public void TakesNaNAsSmallerOfColumnAndNaN()
    {
        Expression query = Orders.Select(o => Math.Min(o.Weight, double.NaN)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT -GREATEST(-t0."Weight", CAST('NaN' AS double precision))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesNaNAsLargerOfColumnAndNaN()
    {
        Expression query = Orders.Select(o => Math.Max(o.Weight, double.NaN)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT GREATEST(t0."Weight", CAST('NaN' AS double precision))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesPositiveZeroAsLargerOfTwoValues()
    {
        Expression query = Orders
            .Select(o => Math.Max(o.Weight, o.Weight * 2))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Weight" = 0) AND ((t0."Weight" * 2) = 0) THEN t0."Weight" + (t0."Weight" * 2) ELSE GREATEST(t0."Weight", t0."Weight" * 2) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesNegativeZeroAsSmallerOfTwoValues()
    {
        Expression query = Orders
            .Select(o => Math.Min(o.Weight, o.Weight * 2))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Weight" = 0) AND ((t0."Weight" * 2) = 0) THEN -(-t0."Weight" - (t0."Weight" * 2)) ELSE -GREATEST(-t0."Weight", -(t0."Weight" * 2)) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesPositiveZeroAsLargerOfColumnAndNegativeZero()
    {
        Expression query = Orders.Select(o => Math.Max(o.Weight, -0.0)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Weight" = 0 THEN t0."Weight" + CAST('-0' AS double precision) ELSE GREATEST(t0."Weight", CAST('-0' AS double precision)) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesNegativeZeroAsSmallerOfColumnAndZero()
    {
        Expression query = Orders.Select(o => Math.Min(o.Weight, 0.0)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Weight" = 0 THEN -(-t0."Weight" - 0) ELSE -GREATEST(-t0."Weight", CAST('-0' AS double precision)) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesLargerOfColumnAndNonZeroConstant()
    {
        Expression query = Orders.Select(o => Math.Max(o.Weight, 1.5)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT GREATEST(t0."Weight", 1.5)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesSmallerOfColumnAndNonZeroConstant()
    {
        Expression query = Orders.Select(o => Math.Min(o.Weight, 1.5)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT -GREATEST(-t0."Weight", -1.5)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesSmallerOfSingleColumnAndConstant()
    {
        Expression query = Orders.Select(o => Math.Min((float)o.Weight, 1.5f)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT -GREATEST(-CAST(t0."Weight" AS real), CAST(-1.5 AS real))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesLargerOfSingleColumnAndZero()
    {
        Expression query = Orders.Select(o => Math.Max((float)o.Weight, 0f)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN CAST(t0."Weight" AS real) = 0 THEN CAST(t0."Weight" AS real) + CAST(0 AS real) ELSE GREATEST(CAST(t0."Weight" AS real), CAST(0 AS real)) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnClampToColumnBelowLowerBound()
    {
        Expression query = Orders
            .Select(o => Math.Clamp(o.Quantity, 5, o.CustomerId))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN 5 > t0."CustomerId" THEN CAST((SELECT 'Math.Clamp: min cannot be greater than max.') AS integer) ELSE LEAST(GREATEST(t0."Quantity", 5), t0."CustomerId") END FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnClampBetweenInvertedConstants()
    {
        Expression query = Orders.Select(o => Math.Clamp(o.Quantity, 10, 5)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN 10 > 5 THEN CAST((SELECT 'Math.Clamp: min cannot be greater than max.') AS integer) ELSE LEAST(GREATEST(t0."Quantity", 10), 5) END FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ClampsBetweenConstantsInOrder()
    {
        Expression query = Orders.Select(o => Math.Clamp(o.Quantity, 5, 10)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LEAST(GREATEST(t0."Quantity", 5), 10)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ClampsFloatingValueKeepingNaN()
    {
        Expression query = Orders.Select(o => Math.Clamp(o.Weight, 1.0, 2.0)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Weight" < 1 THEN 1 WHEN (t0."Weight" > 2) AND (t0."Weight" <> 'NaN') THEN 2 ELSE t0."Weight" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ClampsFloatingValueToColumnBounds()
    {
        Expression query = Orders
            .Select(o => Math.Clamp(o.Weight, -o.Weight, o.Weight * 2))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (-t0."Weight" > (t0."Weight" * 2)) AND (-t0."Weight" <> 'NaN') THEN CAST((SELECT 'Math.Clamp: min cannot be greater than max.') AS double precision) WHEN (t0."Weight" < -t0."Weight") AND (-t0."Weight" <> 'NaN') THEN -t0."Weight" WHEN (t0."Weight" > (t0."Weight" * 2)) AND (t0."Weight" <> 'NaN') THEN t0."Weight" * 2 ELSE t0."Weight" END FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
