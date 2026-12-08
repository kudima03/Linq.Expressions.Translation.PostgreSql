namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// An aggregate over the rows a projection reads is a window over them only in the
// projection itself. In a lambda of a subquery, of an aggregate of a group or of
// another aggregate, PostgreSQL allows no window function, or computes it over the
// rows of the subquery: LINQ to Objects counts the rows projected wherever the
// aggregate is written.
[Collection(SharedDatabase.Name)]
public sealed class WindowAggregateScopeSemanticsTests(Database database)
{
    [Fact]
    public void CountsWithAPredicateThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Above = Customers.Count(c => c.Id * 4 > Orders.Count()),
            })
        );
    }

    [Fact]
    public void SumsASelectorThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Orders.Select(o => new { o.Id, Sum = Customers.Sum(c => Orders.Count()) })
        );
    }

    // ORDER BY takes a window function, which counts the rows of the subquery.
    [Fact]
    public void TakesTheLeastByAKeyThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Nearest = Customers
                    .Select(c => c.Id)
                    .MinBy(id => Math.Abs(id - Orders.Count())),
            })
        );
    }

    [Fact]
    public void QuantifiesWithAPredicateThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Any = Customers.Any(c => c.Id * 4 > Orders.Count()),
                All = Customers.All(c => c.Id * 4 <= Orders.Count()),
            })
        );
    }

    [Fact]
    public void TakesTheFirstWithAPredicateThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                First = Customers
                    .OrderBy(c => c.Id)
                    .Select(c => c.Id)
                    .FirstOrDefault(id => id * 4 > Orders.Count()),
            })
        );
    }

    [Fact]
    public void AggregatesTheRowsProjectedInTheLambdasOfAWindowAggregate()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Later = Orders.Count(x => x.Id > Orders.Count() / 2),
                Scaled = Orders.Sum(x => x.Quantity * Orders.Count()),
                Greatest = Orders.Where(x => x.Id < Orders.Count() / 2).Max(x => x.Id),
                Least = Orders.Select(x => x.Id - Orders.Count()).Min(),
                Any = Orders.Any(x => x.Id > Orders.Count()),
            })
        );
    }

    [Fact]
    public void AggregatesTheRowsFilteredInTheLambdasOfAWindowAggregate()
    {
        database.AssertSameRows(
            Orders
                .Where(o => o.IsPaid)
                .Select(o => new
                {
                    o.Id,
                    Later = Orders
                        .Where(x => x.IsPaid)
                        .Count(x => x.Id > Orders.Where(y => y.IsPaid).Count()),
                    Most = Orders
                        .Where(x => x.IsPaid)
                        .Max(x => Orders.Where(y => y.IsPaid).Count() - x.Quantity),
                })
        );
    }

    [Fact]
    public void AggregatesTheGroupsProjectedInTheLambdasOfAGroupAggregate()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Sum = g.Sum(x => Orders.GroupBy(o => o.CustomerId).Count()),
                    Count = g.Count(x =>
                        x.Quantity < Orders.GroupBy(o => o.CustomerId).Count()
                    ),
                    Greatest = g.Where(x =>
                            x.Quantity < Orders.GroupBy(o => o.CustomerId).Count()
                        )
                        .Max(x => (int?)x.Id),
                    First = g.OrderBy(x =>
                            Math.Abs(
                                x.Quantity - Orders.GroupBy(o => o.CustomerId).Count()
                            )
                        )
                        .ThenBy(x => x.Id)
                        .Select(x => x.Id)
                        .First(),
                })
        );
    }

    [Fact]
    public void KeepsTheWindowOverTheGroupsBesideAGroupAggregate()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Share = g.Count() * 100 / Orders.GroupBy(o => o.CustomerId).Count(),
                })
        );
    }

    [Fact]
    public void AggregatesTheGroupsProjectedInTheSeparatorOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Numbers = string.Join(
                        Orders.GroupBy(o => o.CustomerId).Count().ToString(),
                        g.OrderBy(x => x.Id).Select(x => x.Number)
                    ),
                })
        );
    }

    [Fact]
    public void AggregatesTheRowsProjectedInTheSeparatorOfASubquery()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Regions = string.Join(
                    Orders.Count().ToString(),
                    Customers.OrderBy(c => c.Id).Select(c => c.Region)
                ),
                Written = string.Join(
                    Orders.Count().ToString(),
                    new[] { o.Number, o.Note }
                ),
            })
        );
    }

    [Fact]
    public void CountsWithAPredicateThatAggregatesTheRowsOfAnOver()
    {
        database.AssertSameRows(
            Trees.Over(
                Orders,
                null,
                rows => rows.OrderBy(o => o.Id),
                null,
                (o, w) =>
                    new
                    {
                        o.Id,
                        Number = w.RowNumber(),
                        All = Orders.Count(),
                        Above = Customers.Count(c => c.Id * 4 > Orders.Count()),
                    }
            )
        );
    }

    [Fact]
    public void CountsAJoinedGroupWithAPredicateThatAggregatesTheRowsProjected()
    {
        database.AssertSameRows(
            Customers
                .GroupJoin(Orders, c => c.Id, o => o.CustomerId, (c, os) => new { c, os })
                .Select(x => new
                {
                    x.c.Id,
                    Fewer = x.os.Count(o =>
                        o.Quantity
                        < Customers
                            .GroupJoin(
                                Orders,
                                c => c.Id,
                                o => o.CustomerId,
                                (c, os) => new { c, os }
                            )
                            .Count()
                    ),
                })
        );
    }

    [Fact]
    public void CountsTheRowsThatAggregateTheSameRows()
    {
        database.AssertSameResult(Orders, q => q.Count(o => o.Id > Orders.Count() / 2));
    }
}
