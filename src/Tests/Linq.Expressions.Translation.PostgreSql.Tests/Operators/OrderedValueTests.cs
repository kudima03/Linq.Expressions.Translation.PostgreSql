namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

// The values of a group as an array: the element at a position, which may be computed
// from other aggregates of the group, is read by its subscript, and the values grouped
// again, to count how often each occurs, are the rows of UNNEST. A group by a constant
// is a whole query.
public sealed record OrderedValueTests
{
    public static TheoryData<
        Expression<Func<IGrouping<int, Order>, object?>>,
        string
    > Values =>
        new()
        {
            {
                g => g.Select(o => o.Discount).Order().ElementAtOrDefault(0),
                "(ARRAY_AGG(t0.\"Discount\" ORDER BY t0.\"Discount\" NULLS FIRST))[1]"
            },
            {
                g => g.Select(o => o.Id).OrderDescending().ElementAtOrDefault(2),
                "COALESCE((ARRAY_AGG(t0.\"Id\" ORDER BY t0.\"Id\" DESC))[3], 0)"
            },
            {
                g =>
                    g.Select(o => o.Discount)
                        .Where(v => v != null)
                        .Order()
                        .ElementAtOrDefault(
                            (int)
                                Math.Floor((g.Count(o => o.Discount != null) - 1) * 0.25m)
                        ),
                "(ARRAY_AGG(t0.\"Discount\" ORDER BY t0.\"Discount\") FILTER (WHERE t0.\"Discount\" IS NOT NULL))[CAST(TRUNC(FLOOR(CAST(CAST(COUNT(*) FILTER (WHERE t0.\"Discount\" IS NOT NULL) AS integer) - 1 AS numeric) * 0.25)) AS integer) + 1]"
            },
            {
                g =>
                    g.OrderBy(o => o.CreatedAt)
                        .ThenBy(o => o.Id)
                        .Select(o => o.Note)
                        .ElementAtOrDefault(g.Count() / 2),
                "(ARRAY_AGG(t0.\"Note\" ORDER BY t0.\"CreatedAt\", t0.\"Id\"))[(CAST(COUNT(*) AS integer) / 2) + 1]"
            },
            {
                g =>
                    g.Select(o => o.Number)
                        .Order(PostgreSqlCollation.C)
                        .ElementAtOrDefault(1),
                "(ARRAY_AGG(t0.\"Number\" ORDER BY t0.\"Number\" COLLATE \"C\"))[2]"
            },
            {
                g => g.Select(o => o.Id).Order().ElementAtOrDefault(int.MaxValue),
                "COALESCE((ARRAY_AGG(t0.\"Id\" ORDER BY t0.\"Id\"))[2147483647], 0)"
            },
            {
                g => g.Select(o => o.Id).Order().ElementAtOrDefault(-1),
                "COALESCE((ARRAY_AGG(t0.\"Id\" ORDER BY t0.\"Id\"))[0], 0)"
            },
            {
                g => g.Select(o => o.Quantity).Distinct().Order().ElementAtOrDefault(1),
                "COALESCE((ARRAY(SELECT u.v FROM UNNEST(ARRAY_AGG(t0.\"Quantity\" ORDER BY t0.\"Quantity\")) WITH ORDINALITY AS u (v, i) GROUP BY u.v ORDER BY MIN(u.i)))[2], 0)"
            },
            {
                g => g.Select(o => o.Id).Order().First(),
                "(ARRAY_AGG(t0.\"Id\" ORDER BY t0.\"Id\"))[1]"
            },
            {
                g => g.Select(o => o.Id).OrderDescending().Last(),
                "(ARRAY_AGG(t0.\"Id\" ORDER BY t0.\"Id\"))[1]"
            },
            {
                g =>
                    g.Select(o => o.Number)
                        .Where(v => v != "")
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key, PostgreSqlCollation.C)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                "(SELECT t1.\"Value\" FROM UNNEST(ARRAY_AGG(t0.\"Number\") FILTER (WHERE t0.\"Number\" <> '')) AS t1 (\"Value\") GROUP BY t1.\"Value\" ORDER BY CAST(COUNT(*) AS integer) DESC, t1.\"Value\" COLLATE \"C\" LIMIT 1)"
            },
            {
                g =>
                    g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                "COALESCE((SELECT t1.\"Value\" FROM UNNEST(ARRAY_AGG(t0.\"Quantity\")) AS t1 (\"Value\") GROUP BY t1.\"Value\" ORDER BY CAST(COUNT(*) AS integer) DESC, t1.\"Value\" LIMIT 1), 0)"
            },
            {
                g => g.Select(o => o.Quantity).GroupBy(v => v).Count(),
                "(SELECT CAST(COUNT(*) AS integer) FROM (SELECT t1.\"Value\" FROM UNNEST(ARRAY_AGG(t0.\"Quantity\")) AS t1 (\"Value\") GROUP BY t1.\"Value\") AS t2)"
            },
            {
                g =>
                    g.OrderBy(o => o.Id)
                        .Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                "COALESCE((SELECT t1.\"Value\" FROM UNNEST(ARRAY_AGG(t0.\"Quantity\" ORDER BY t0.\"Id\")) WITH ORDINALITY AS t1 (\"Value\", \"$position\") GROUP BY t1.\"Value\" ORDER BY CAST(COUNT(*) AS integer) DESC, MIN(t1.\"$position\") LIMIT 1), 0)"
            },
            {
                g =>
                    g.Select(o =>
                            (DateTime?)DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc)
                        )
                        .Order()
                        .ElementAtOrDefault(0),
                "(ARRAY_AGG(t0.\"CreatedAt\" ORDER BY t0.\"CreatedAt\"))[1] AT TIME ZONE 'UTC'"
            },
            {
                g =>
                    g.Select(o =>
                            (DateTime?)DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc)
                        )
                        .GroupBy(v => v)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                "(SELECT t1.\"Value\" FROM UNNEST(ARRAY_AGG(t0.\"CreatedAt\")) AS t1 (\"Value\") GROUP BY t1.\"Value\" LIMIT 1) AT TIME ZONE 'UTC'"
            },
        };

    [Theory]
    [MemberData(nameof(Values))]
    public void TranslatesValuesOfAGroup(
        Expression<Func<IGrouping<int, Order>, object?>> selector,
        string expected
    )
    {
        Expression query = Orders.GroupBy(o => o.CustomerId).Select(selector).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT {expected}
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAWholeQueryAsOneGroup()
    {
        IQueryable<Order> paid = Orders.Where(o => o.IsPaid);
        Expression query = Customers
            .Select(c =>
                paid.GroupBy(o => 1)
                    .Select(g =>
                        g.Select(o => (decimal?)o.Total)
                            .Order()
                            .ElementAtOrDefault(g.Count() / 2)
                    )
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (
                    SELECT (ARRAY_AGG(t1."Total" ORDER BY t1."Total"))[(CAST(COUNT(*) AS integer) / 2) + 1]
                    FROM "Order" AS t1
                    WHERE t1."IsPaid"
                    GROUP BY CAST(1 AS integer)
                    LIMIT 1
                )
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GroupsTheElementsOfAnArrayColumn()
    {
        Expression query = Orders
            .Select(o =>
                o.Tags.GroupBy(t => t)
                    .OrderByDescending(q => q.Count())
                    .Select(q => q.Key)
                    .FirstOrDefault()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (
                    SELECT t1."Value"
                    FROM UNNEST(t0."Tags") WITH ORDINALITY AS t1 ("Value", "$position")
                    GROUP BY t1."Value"
                    ORDER BY CAST(COUNT(*) AS integer) DESC, MIN(t1."$position")
                    LIMIT 1
                )
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    public static TheoryData<
        Expression<Func<IGrouping<int, Order>, object?>>,
        string
    > Rejected =>
        new()
        {
            { g => g.Select(o => o.Id).Order().ElementAt(0), "use ElementAtOrDefault" },
            {
                g => g.Select(o => o.Id).Order().ElementAtOrDefault(new Index(1, true)),
                "Enumerable.ElementAtOrDefault"
            },
            { g => g.Select(o => o.Id).ElementAtOrDefault(0), "sorted with OrderBy" },
            {
                g => g.OrderBy(o => o.Id).ElementAtOrDefault(0),
                "select the value before ElementAtOrDefault"
            },
            {
                g => g.Select(o => o.Number).Order(StringComparer.CurrentCulture).First(),
                "Enumerable.Order"
            },
            { g => g.Select(o => o.Id).Order().Order().First(), "already ordered" },
            { g => g.GroupBy(o => o.Id).Count(), "select the value before GroupBy" },
            {
                g => g.Select(o => o.Id).Distinct().GroupBy(v => v).Count(),
                "'GroupBy' of the distinct values"
            },
            {
                g => g.OrderBy(o => o.Id).Select(o => o.Tags).ElementAtOrDefault(0),
                "arrays"
            },
            { g => g.Select(o => o.Tags).GroupBy(v => v).Count(), "arrays" },
            { g => g.Select(o => 1).GroupBy(v => v).Count(), "reads no column" },
            { g => g.Select(o => o.Id).GroupBy(v => v), "cannot be projected" },
        };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void RejectsValuesWithoutEquivalent(
        Expression<Func<IGrouping<int, Order>, object?>> selector,
        string message
    )
    {
        Expression query = Orders.GroupBy(o => o.CustomerId).Select(selector).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsGroupingTheBytesOfAContent()
    {
        Expression query = Attachments
            .Select(a => a.Content.GroupBy(b => b).Count())
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains("GroupBy", exception.Message, StringComparison.Ordinal);
    }
}
