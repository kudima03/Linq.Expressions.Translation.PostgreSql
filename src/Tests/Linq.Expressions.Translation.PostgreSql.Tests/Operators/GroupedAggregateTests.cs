namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

/// <summary>
/// An aggregate of a value selected of groups reads it from the SELECT that computes
/// the groups, as after a Select.
/// </summary>
public sealed record GroupedAggregateTests
{
    [Fact]
    public void TakesTheMaximumOfGroupsOfValues()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Select(o => o.Quantity).GroupBy(v => v).Max(v => v.Count()))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT MAX(t2."Value")
                FROM (SELECT CAST(COUNT(*) AS integer) AS "Value" FROM UNNEST(ARRAY_AGG(t0."Quantity")) AS t1 ("Value")
                GROUP BY t1."Value") AS t2)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheMinimumOfGroupsOfValues()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Select(o => o.Quantity).GroupBy(v => v).Min(v => v.Count()))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT MIN(t2."Value")
                FROM (SELECT CAST(COUNT(*) AS integer) AS "Value" FROM UNNEST(ARRAY_AGG(t0."Quantity")) AS t1 ("Value")
                GROUP BY t1."Value") AS t2)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AddsUpGroupsOfValues()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Select(o => o.Quantity).GroupBy(v => v).Sum(v => v.Count()))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT CAST(COALESCE(SUM(t2."Value"), 0) AS integer)
                FROM (SELECT CAST(COUNT(*) AS integer) AS "Value" FROM UNNEST(ARRAY_AGG(t0."Quantity")) AS t1 ("Value")
                GROUP BY t1."Value") AS t2)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheMaximumOfTheGroupsOfASubquery()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .Where(o => o.CustomerId == c.Id)
                    .GroupBy(o => o.Status)
                    .Max(g => g.Count())
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT MAX(t2."Value")
                FROM (SELECT CAST(COUNT(*) AS integer) AS "Value" FROM "Order" AS t1
                WHERE t1."CustomerId" = t0."Id"
                GROUP BY t1."Status") AS t2)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AveragesGroupsOfValues()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                g.Select(o => o.Quantity).GroupBy(v => v).Average(v => v.Count())
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT CAST(AVG(t2."Value") AS double precision) FROM (SELECT
                CAST(COUNT(*) AS integer) AS "Value" FROM
                UNNEST(ARRAY_AGG(t0."Quantity")) AS t1 ("Value")
                GROUP BY t1."Value") AS t2)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
