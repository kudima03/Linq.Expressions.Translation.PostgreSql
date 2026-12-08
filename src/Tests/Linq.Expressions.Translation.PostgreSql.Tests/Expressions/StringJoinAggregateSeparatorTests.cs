namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A separator that aggregates the group cannot stand inside STRING_AGG, an aggregate
// itself, whichever aggregate it is: one over the elements in an order, their first or
// the last of their distinct values. The values are aggregated into an array and
// joined outside it.
public sealed record StringJoinAggregateSeparatorTests
{
    [Fact]
    public void JoinsWithASeparatorJoinedFromTheGroup()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Numbers = string.Join(
                    string.Join(
                        "",
                        g.OrderBy(x => x.Id).Select(x => x.Number.Substring(0, 1))
                    ),
                    g.OrderBy(x => x.Id).Select(x => x.Number)
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", COALESCE(ARRAY_TO_STRING(ARRAY_AGG(t0."Number" ORDER BY t0."Id"), COALESCE(STRING_AGG(SUBSTRING(t0."Number", 1, 1), '' ORDER BY t0."Id"), ''), ''), '') AS "Numbers"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsWithTheFirstElementAsSeparator()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Notes = string.Join(
                    g.OrderBy(x => x.Id).Select(x => x.Number).First(),
                    g.OrderBy(x => x.Id).Select(x => x.Note).Distinct()
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", ARRAY_TO_STRING(ARRAY(
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Note" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i)
                ), (ARRAY_AGG(t0."Number" ORDER BY t0."Id"))[1], '') AS "Notes"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsWithTheLastDistinctValueAsSeparator()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Numbers = string.Join(
                    g.OrderBy(x => x.Id).Select(x => x.Note).Distinct().Last() ?? "-",
                    g.Where(x => x.IsPaid)
                        .OrderByDescending(x => x.Id)
                        .Select(x => x.Number)
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", COALESCE(ARRAY_TO_STRING(ARRAY_AGG(t0."Number" ORDER BY t0."Id" DESC) FILTER (WHERE t0."IsPaid"), COALESCE((
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Note" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i) DESC
                    LIMIT 1
                ), '-'), ''), '') AS "Numbers"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A subquery cannot name an aggregate, so the quotient of one is written twice:
    // STRING_AGG and the distinct values of a group are aggregates as well.
    [Fact]
    public void WritesAQuotientOfAnAggregateInAnOrderTwice()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Joined = string.Join(",", g.Select(x => x.Number)).Length / 7m,
                Last = g.OrderBy(y => y.Id).Select(y => y.Total).Distinct().Last() / 7m,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", TRIM_SCALE(ROUND(ROUND(CAST(LENGTH(COALESCE(STRING_AGG(t0."Number", ','), '')) AS numeric), 30) / 7, 29 - LENGTH(CAST(TRUNC(ABS(ROUND(CAST(LENGTH(COALESCE(STRING_AGG(t0."Number", ','), '')) AS numeric), 30) / 7) / 0.79228162514264337593543950335) AS text)))) AS "Joined", TRIM_SCALE(ROUND(ROUND((
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Total" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i) DESC
                    LIMIT 1
                ), 30) / 7, 29 - LENGTH(CAST(TRUNC(ABS(ROUND((
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Total" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i) DESC
                    LIMIT 1
                ), 30) / 7) / 0.79228162514264337593543950335) AS text)))) AS "Last"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
