namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

// PostgreSQL orders uuids as Guid.CompareTo does but has no MIN or MAX of them: the
// extreme is that of their texts in the "C" collation, whose digits are in that order.
public sealed record UuidExtremeTests
{
    private static string Translated(Expression query)
    {
        return new PostgreSqlQuery(query).TextValue;
    }

    [Fact]
    public void TakesTheMinimumOfAGuid()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(MIN(CAST(t0."TrackingId" AS text) COLLATE "C") AS uuid)
                FROM "Order" AS t0
                """
            ),
            Translated(Orders.Executed(q => q.Min(o => o.TrackingId)))
        );
    }

    [Fact]
    public void TakesTheMaximumOfSelectedAndFilteredGuids()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(MAX(CAST(t0."TrackingId" AS text) COLLATE "C") AS uuid)
                FROM "Order" AS t0
                WHERE t0."IsPaid"
                """
            ),
            Translated(
                Orders.Executed(q =>
                    q.Where(o => o.IsPaid).Select(o => (Guid?)o.TrackingId).Max()
                )
            )
        );
    }

    [Fact]
    public void TakesTheDefaultOfNoGuid()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT CAST(MIN(CAST(t0."TrackingId" AS text) COLLATE "C") AS uuid) FROM "Order" AS t0), UUID '00000000-0000-0000-0000-000000000000')
                """
            ),
            Translated(
                Orders.Executed(q => q.Select(o => o.TrackingId).DefaultIfEmpty().Min())
            )
        );
    }

    [Fact]
    public void TakesTheExtremesOfAGroup()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                First = g.Min(o => o.TrackingId),
                Paid = g.Where(o => o.IsPaid).Max(o => (Guid?)o.TrackingId),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", CAST(MIN(CAST(t0."TrackingId" AS text) COLLATE "C") AS uuid) AS "First", CAST(MAX(CAST(t0."TrackingId" AS text) COLLATE "C") FILTER (WHERE t0."IsPaid") AS uuid) AS "Paid"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            Translated(query)
        );
    }

    [Fact]
    public void TakesTheExtremeOfAllRowsNextToEachRow()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Last = Orders.Max(x => x.TrackingId) })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(MAX(CAST(t0."TrackingId" AS text) COLLATE "C") OVER () AS uuid) AS "Last"
                FROM "Order" AS t0
                """
            ),
            Translated(query)
        );
    }

    [Fact]
    public void TakesTheExtremesOfAWindow()
    {
        Expression query = Trees
            .Over(
                Orders,
                o => o.CustomerId,
                rows => rows.OrderBy(o => o.Id),
                PostgreSqlFrame.Rows(-1, 0),
                (o, w) => new { o.Id, Least = w.Rows.Min(x => x.TrackingId) }
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(MIN(CAST(t0."TrackingId" AS text) COLLATE "C") OVER (PARTITION BY t0."CustomerId" ORDER BY t0."Id" ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS uuid) AS "Least"
                FROM "Order" AS t0
                """
            ),
            Translated(query)
        );
    }
}
