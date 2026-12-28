namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

/// <summary>
/// PostgreSQL computes an aggregate in the SELECT whose columns it reads: one over a
/// group that reads only a row of a query around it is held by a FILTER that keeps
/// every row of the group and reads a column of it.
/// </summary>
public sealed record GroupOwnershipTests
{
    [Fact]
    public void AggregatesAnOuterValueInTheQueryOfTheGroup()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Max(o => c.Id))
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT MAX(t0."Id") FILTER (WHERE (t1."Id" IS NULL) IS NOT NULL)
                FROM "Order" AS t1
                GROUP BY t1."Status"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsTheElementsAnOuterValueKeeps()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Count(o => c.Id > 1))
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT CAST(COUNT(*) FILTER (WHERE (t0."Id" > 1) AND ((t1."Id" IS NULL) IS NOT NULL)) AS integer)
                FROM "Order" AS t1
                GROUP BY t1."Status"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheFirstOfOuterValues()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Select(o => c.Id).First())
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT (ARRAY_AGG(t0."Id") FILTER (WHERE (t1."Id" IS NULL) IS NOT NULL))[1]
                FROM "Order" AS t1
                GROUP BY t1."Status"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The outer row is read in the subquery only.
    [Fact]
    public void AggregatesASubqueryOfAnOuterValue()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Max(o => Customers.Count(x => x.Id < c.Id)))
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT MAX((SELECT CAST(COUNT(*) AS integer) FROM "Customer" AS t3 WHERE t3."Id" < t0."Id")) FILTER (WHERE (t1."Id" IS NULL) IS NOT NULL)
                FROM "Order" AS t1
                GROUP BY t1."Status"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // An aggregate that reads the rows of its group is computed there by itself.
    [Fact]
    public void AggregatesAValueOfTheGroupBesideAnOuterOne()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Max(o => c.Id + o.Id))
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT MAX(t0."Id" + t1."Id")
                FROM "Order" AS t1
                GROUP BY t1."Status"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsTheOccurrencesOfAConstant()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Select(o => 1).GroupBy(v => v).Count())
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT CAST(COUNT(*) AS integer)
                FROM (SELECT t1."Value" FROM UNNEST(ARRAY_AGG(1)
                FILTER (WHERE (t0."Id" IS NULL) IS NOT NULL)) AS t1 ("Value")
                GROUP BY t1."Value") AS t2)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersGroupsByAnOuterValueAsItIs()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .OrderBy(o => c.Id)
                    .GroupBy(o => o.Quantity)
                    .Select(g => g.Key)
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT t1."Quantity"
                FROM "Order" AS t1
                GROUP BY t1."Quantity"
                ORDER BY t0."Id"
                LIMIT 1), 0)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsAnAggregateOfOuterValuesOverRowsWithoutColumns()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .Select(o => c.Id)
                    .GroupBy(v => v)
                    .Select(g => g.Sum())
                    .FirstOrDefault()
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains("query around it", exception.Message, StringComparison.Ordinal);
    }

    // ERROR: aggregate function calls cannot be nested.
    [Fact]
    public void RejectsAnAggregateOfTheGroupForEachOfItsElements()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Count(o => o.Quantity == g.Min(x => x.Quantity)))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains("nest", exception.Message, StringComparison.Ordinal);
    }
}
