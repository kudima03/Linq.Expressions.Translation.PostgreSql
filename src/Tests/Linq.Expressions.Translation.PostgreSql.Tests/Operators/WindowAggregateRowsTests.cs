namespace Linq.Expressions.Translation.PostgreSql.Tests.Operators;

// Whether an aggregate reads the rows a projection reads is decided by comparing
// their trees: the same operators with the same lambdas, whatever their parameters are
// named, are the same rows, and a window over them; a lambda that differs in a branch,
// a member, a constant or the order of its initializers reads other rows, a subquery.
public sealed record WindowAggregateRowsTests
{
    [Fact]
    public void ComparesTheBranchesOfAConditional()
    {
        Expression query = Orders
            .Where(o => o.IsPaid ? o.Quantity > 1 : o.Quantity > 2)
            .Select(o => new
            {
                o.Id,
                Same = Orders
                    .Where(x => x.IsPaid ? x.Quantity > 1 : x.Quantity > 2)
                    .Count(),
                Test = Orders
                    .Where(x => !x.IsPaid ? x.Quantity > 1 : x.Quantity > 2)
                    .Count(),
                Taken = Orders
                    .Where(x => x.IsPaid ? x.Quantity > 3 : x.Quantity > 2)
                    .Count(),
                Other = Orders
                    .Where(x => x.IsPaid ? x.Quantity > 1 : x.Quantity > 3)
                    .Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE CASE WHEN NOT t1."IsPaid" THEN t1."Quantity" > 1 ELSE t1."Quantity" > 2 END
                ) AS "Test", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                    WHERE CASE WHEN t2."IsPaid" THEN t2."Quantity" > 3 ELSE t2."Quantity" > 2 END
                ) AS "Taken", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t3
                    WHERE CASE WHEN t3."IsPaid" THEN t3."Quantity" > 1 ELSE t3."Quantity" > 3 END
                ) AS "Other"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."IsPaid" THEN t0."Quantity" > 1 ELSE t0."Quantity" > 2 END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTheMembersOfAnAnonymousProjection()
    {
        Expression query = Orders
            .Select(o => new { o.Id, o.Total })
            .Select(p => new
            {
                p.Id,
                Same = Orders.Select(o => new { o.Id, o.Total }).Sum(x => x.Total),
                Value = Orders
                    .Select(o => new { o.Id, Total = o.Total * 2 })
                    .Sum(x => x.Total),
                Member = Orders
                    .Select(o => new { Id = o.Quantity, o.Total })
                    .Sum(x => x.Id),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", COALESCE(SUM(t0."Total") OVER (), 0) AS "Same", (
                    SELECT COALESCE(SUM(t1."Total" * 2), 0)
                    FROM "Order" AS t1
                ) AS "Value", (
                    SELECT CAST(COALESCE(SUM(t2."Quantity"), 0) AS integer)
                    FROM "Order" AS t2
                ) AS "Member"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTheArgumentsOfAConstructor()
    {
        Expression query = Orders
            .Select(o => new ValueTuple<int, decimal>(o.Id, o.Total))
            .Select(p => new
            {
                p.Item1,
                Same = Orders
                    .Select(o => new ValueTuple<int, decimal>(o.Id, o.Total))
                    .Sum(x => x.Item2),
                Other = Orders
                    .Select(o => new ValueTuple<int, decimal>(o.Quantity, o.Total))
                    .Sum(x => x.Item1),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id" AS "Item1", COALESCE(SUM(t0."Total") OVER (), 0) AS "Same", (
                    SELECT CAST(COALESCE(SUM(t1."Quantity"), 0) AS integer)
                    FROM "Order" AS t1
                ) AS "Other"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The same initializers in another order build the same object, but are not
    // compared as the same tree: the aggregate stays a subquery, which is as correct.
    [Fact]
    public void ComparesTheInitializersOfAnObject()
    {
        Expression query = Orders
            .Select(o => new CustomerCard { Id = o.Id, Title = o.Number })
            .Select(p => new
            {
                p.Id,
                Same = Orders
                    .Select(o => new CustomerCard { Id = o.Id, Title = o.Number })
                    .Max(x => x.Id),
                Value = Orders
                    .Select(o => new CustomerCard { Id = o.Quantity, Title = o.Number })
                    .Max(x => x.Id),
                Order = Orders
                    .Select(o => new CustomerCard { Title = o.Number, Id = o.Id })
                    .Max(x => x.Id),
                Fewer = Orders.Select(o => new CustomerCard { Id = o.Id }).Max(x => x.Id),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", MAX(t0."Id") OVER () AS "Same", (
                    SELECT MAX(t1."Quantity")
                    FROM "Order" AS t1
                ) AS "Value", (
                    SELECT MAX(t2."Id")
                    FROM "Order" AS t2
                ) AS "Order", (
                    SELECT MAX(t3."Id")
                    FROM "Order" AS t3
                ) AS "Fewer"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTheElementsOfAnArray()
    {
        Expression query = Orders
            .Where(o => new[] { o.Quantity, o.Id }.Max() > 2)
            .Select(o => new
            {
                o.Id,
                Same = Orders.Where(x => new[] { x.Quantity, x.Id }.Max() > 2).Count(),
                Order = Orders.Where(x => new[] { x.Id, x.Quantity }.Min() > 2).Count(),
                More = Orders.Where(x => new[] { x.Quantity, x.Id, 1 }.Max() > 2).Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE LEAST(t1."Id", t1."Quantity") > 2
                ) AS "Order", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                    WHERE GREATEST(t2."Quantity", t2."Id", 1) > 2
                ) AS "More"
                FROM "Order" AS t0
                WHERE GREATEST(t0."Quantity", t0."Id") > 2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTheBoundsOfAnArray()
    {
        Expression query = Orders
            .Where(o => new int[o.Quantity].Max() == 0)
            .Select(o => new
            {
                o.Id,
                Same = Orders.Where(x => new int[x.Quantity].Max() == 0).Count(),
                Other = Orders.Where(x => new int[x.Id].Max() == 0).Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE CASE WHEN t1."Id" > 0 THEN 0 ELSE NULL END IS NOT DISTINCT
                    FROM 0
                ) AS "Other"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Quantity" > 0 THEN 0 ELSE NULL END IS NOT DISTINCT
                FROM 0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTheOperandsThatFailedToEvaluate()
    {
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Quantity >= 0 || 1 / zero > 0)
            .Select(o => new
            {
                o.Id,
                Same = Orders.Where(x => x.Quantity >= 0 || 1 / zero > 0).Count(),
                Other = Orders.Where(x => x.Quantity >= 0 || 2 / zero > 0).Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE CASE WHEN t1."Quantity" >= 0 THEN TRUE ELSE ((SELECT 2) / 0) > 0 END
                ) AS "Other"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Quantity" >= 0 THEN TRUE ELSE ((SELECT 1) / 0) > 0 END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Two variables of one value read the same rows; a value of another type does not.
    [Fact]
    public void ComparesCapturedValues()
    {
        int limit = 2;
        int same = 2;
        int other = 3;

        Expression query = Orders
            .Where(o => o.Quantity > limit)
            .Select(o => new
            {
                o.Id,
                Same = Orders.Where(x => x.Quantity > same).Count(),
                Other = Orders.Where(x => x.Quantity > other).Count(),
                Typed = Orders.Where(x => x.Quantity > (long)same).Count(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE t1."Quantity" > 3
                ) AS "Other", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                    WHERE CAST(t2."Quantity" AS bigint) > 2
                ) AS "Typed"
                FROM "Order" AS t0
                WHERE t0."Quantity" > 2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A captured query is its tree, not the table of its element type: one that
    // filters other rows is a subquery.
    [Fact]
    public void ComparesTheRowsOfACapturedQuery()
    {
        IQueryable<Order> paid = Orders.Where(o => o.IsPaid);
        IQueryable<Order> unpaid = Orders.Where(o => !o.IsPaid);

        Expression query = paid.Select(o => new
        {
            o.Id,
            Same = paid.Count(),
            Written = Orders.Where(x => x.IsPaid).Count(),
            Other = unpaid.Count(),
            All = Orders.Count(),
        }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(COUNT(*) OVER () AS integer) AS "Same", CAST(COUNT(*) OVER () AS integer) AS "Written", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t1
                    WHERE NOT t1."IsPaid"
                ) AS "Other", (
                    SELECT CAST(COUNT(*) AS integer)
                    FROM "Order" AS t2
                ) AS "All"
                FROM "Order" AS t0
                WHERE t0."IsPaid"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // PostgreSQL allows no aggregate in the FILTER of a window aggregate, also not
    // STRING_AGG or ARRAY_AGG in an order: the filter chooses the argument.
    [Fact]
    public void ReadsTheGroupsFilteredByAnAggregateOfTheirElementsInOrder()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Joined = Orders
                    .GroupBy(o => o.CustomerId)
                    .Count(x => string.Join(",", x.Select(y => y.Number)).Length > 6),
                Distinct = Orders
                    .GroupBy(o => o.CustomerId)
                    .Count(x =>
                        string.Join(
                            ",",
                            x.OrderBy(y => y.Id).Select(y => y.Note).Distinct()
                        ).Length > 6
                    ),
                Last = Orders
                    .GroupBy(o => o.CustomerId)
                    .Count(x =>
                        x.OrderBy(y => y.Id).Select(y => y.Note).Distinct().Last() != null
                    ),
                First = Orders
                    .GroupBy(o => o.CustomerId)
                    .Count(x => x.OrderBy(y => y.Id).Select(y => y.Quantity).First() > 1),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", CAST(COUNT(CASE WHEN LENGTH(COALESCE(STRING_AGG(t0."Number", ','), '')) > 6 THEN 1 END) OVER () AS integer) AS "Joined", CAST(COUNT(CASE WHEN LENGTH(ARRAY_TO_STRING(ARRAY(
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Note" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i)
                ), ',', '')) > 6 THEN 1 END) OVER () AS integer) AS "Distinct", CAST(COUNT(CASE WHEN (
                    SELECT u.v
                    FROM UNNEST(ARRAY_AGG(t0."Note" ORDER BY t0."Id")) WITH ORDINALITY AS u (v, i)
                    GROUP BY u.v
                    ORDER BY MIN(u.i) DESC
                    LIMIT 1
                ) IS NOT NULL THEN 1 END) OVER () AS integer) AS "Last", CAST(COUNT(CASE WHEN (ARRAY_AGG(t0."Quantity" ORDER BY t0."Id"))[1] > 1 THEN 1 END) OVER () AS integer) AS "First"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
