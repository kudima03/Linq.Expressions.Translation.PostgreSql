namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// The rows of a frame sorted by the value read of them are ARRAY_SORT of a window
// ARRAY_AGG, read by a subscript, as PostgreSQL sorts no window aggregate; as an array
// they are that aggregate, which the projection after the window reads as rows.
public sealed record FrameValueTests
{
    public static TheoryData<
        Expression<Func<Order, PostgreSqlWindow<Order>, object?>>,
        string
    > Values =>
        new()
        {
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Total)
                        .Order()
                        .ElementAtOrDefault(w.Rows.Count() / 2),
                "COALESCE((ARRAY_SORT(ARRAY_AGG(t0.\"Total\") OVER (ORDER BY t0.\"Id\")))[(CAST(COUNT(*) OVER (ORDER BY t0.\"Id\") AS integer) / 2) + 1], 0)"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Total)
                        .OrderByDescending(v => v)
                        .ElementAtOrDefault(0),
                "COALESCE((ARRAY_SORT(ARRAY_AGG(t0.\"Total\") OVER (ORDER BY t0.\"Id\"), TRUE))[1], 0)"
            },
            {
                (o, w) => w.Rows.Select(x => x.Priority).Order().ElementAtOrDefault(0),
                "(ARRAY_SORT(ARRAY_AGG(t0.\"Priority\") OVER (ORDER BY t0.\"Id\"), FALSE, TRUE))[1]"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Priority)
                        .OrderDescending()
                        .ElementAtOrDefault(0),
                "(ARRAY_SORT(ARRAY_AGG(t0.\"Priority\") OVER (ORDER BY t0.\"Id\"), TRUE, FALSE))[1]"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Discount)
                        .OrderBy(v => v)
                        .Where(v => v != null)
                        .ElementAtOrDefault(1),
                "(ARRAY_SORT(ARRAY_AGG(t0.\"Discount\") FILTER (WHERE t0.\"Discount\" IS NOT NULL) OVER (ORDER BY t0.\"Id\")))[2]"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Number)
                        .Order(PostgreSqlCollation.C)
                        .ElementAtOrDefault(0),
                "(ARRAY_SORT(ARRAY_AGG(t0.\"Number\" COLLATE \"C\") OVER (ORDER BY t0.\"Id\")))[1] COLLATE \"default\""
            },
            {
                (o, w) => w.Rows.Select(x => x.Number).ToArray(),
                "ARRAY_AGG(t0.\"Number\") OVER (ORDER BY t0.\"Id\")"
            },
            {
                (o, w) => string.Join(", ", w.Rows.Select(x => x.Number).ToArray()),
                "ARRAY_TO_STRING(ARRAY_AGG(t0.\"Number\") OVER (ORDER BY t0.\"Id\"), ', ', '')"
            },
        };

    [Theory]
    [MemberData(nameof(Values))]
    public void TranslatesValuesOfAFrame(
        Expression<Func<Order, PostgreSqlWindow<Order>, object?>> selector,
        string expected
    )
    {
        Expression query = Trees
            .Over(Orders, null, rows => rows.OrderBy(o => o.Id), null, selector)
            .Expression;

        Assert.Equal(
            Sql.Valid($"SELECT {expected} FROM \"Order\" AS t0"),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GroupsTheRowsOfAFrameInADerivedTable()
    {
        Expression query = Trees
            .Over(
                Orders,
                o => o.CustomerId,
                rows => rows.OrderBy(o => o.Id),
                PostgreSqlFrame.Rows(-3, -1),
                (o, w) =>
                    new { o.Id, Quantities = w.Rows.Select(x => x.Quantity).ToArray() }
            )
            .Select(r => new
            {
                r.Id,
                Mode = r
                    .Quantities.GroupBy(v => v)
                    .OrderByDescending(q => q.Count())
                    .ThenBy(q => q.Key)
                    .Select(q => q.Key)
                    .FirstOrDefault(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Id", COALESCE((
                    SELECT t2."Value"
                    FROM UNNEST(t1."Quantities") WITH ORDINALITY AS t2 ("Value", "$position")
                    GROUP BY t2."Value"
                    ORDER BY CAST(COUNT(*) AS integer) DESC, t2."Value", MIN(t2."$position")
                    LIMIT 1
                ), 0) AS "Mode"
                FROM (
                    SELECT t0."Id", COALESCE(ARRAY_AGG(t0."Quantity") OVER (PARTITION BY t0."CustomerId" ORDER BY t0."Id" ROWS BETWEEN 3 PRECEDING AND 1 PRECEDING), '{}') AS "Quantities"
                    FROM "Order" AS t0
                ) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    public static TheoryData<
        Expression<Func<Order, PostgreSqlWindow<Order>, object?>>,
        string
    > Rejected =>
        new()
        {
            {
                (o, w) => w.Rows.Select(x => x.Id).ElementAtOrDefault(0),
                "sorted with OrderBy"
            },
            {
                (o, w) => w.Rows.Select(x => x.Id).Order().ElementAt(0),
                "use ElementAtOrDefault"
            },
            { (o, w) => w.Rows.OrderBy(x => x.Id).Count(), "single value" },
            {
                (o, w) => w.Rows.Select(x => x.Id).OrderBy(v => -v).ElementAtOrDefault(0),
                "sorts them by the value"
            },
            {
                (o, w) => w.Rows.Select(x => x.Weight).Order().ElementAtOrDefault(0),
                "NaN"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Number)
                        .Order(StringComparer.CurrentCulture)
                        .ElementAtOrDefault(0),
                "Enumerable.Order"
            },
            {
                (o, w) =>
                    w
                        .Rows.Select(x => x.Id)
                        .Order()
                        .Select(v => -v)
                        .ElementAtOrDefault(0),
                "before it is sorted"
            },
            {
                (o, w) =>
                    w.Rows.Select(x => x.Id).Order().ThenBy(v => v).ElementAtOrDefault(0),
                "Enumerable.ThenBy"
            },
            { (o, w) => w.Rows.Select(x => x.Id).Order().ToArray(), "'ToArray'" },
            {
                (o, w) =>
                    w
                        .Rows.Select(x =>
                            DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc)
                        )
                        .ToArray(),
                "Unspecified"
            },
            { (o, w) => w.Rows.Select(x => x.Tags).ToArray(), "arrays" },
            {
                (o, w) => w.Rows.Select(x => x.Id).ToArray().GroupBy(v => v).Count(),
                "outside the selector of its Over"
            },
        };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void RejectsValuesWithoutEquivalent(
        Expression<Func<Order, PostgreSqlWindow<Order>, object?>> selector,
        string message
    )
    {
        Expression query = Trees
            .Over(Orders, null, rows => rows.OrderBy(o => o.Id), null, selector)
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }
}
