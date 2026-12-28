namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// PostgreSQL computes an aggregate in the SELECT whose columns it reads: one over the
// elements of a group that reads only a row of a query around it is that query's.
// Observed: ERROR: subquery uses ungrouped column "t0.Id" from outer query, and one
// row in the place of all, the outer rows aggregated, where nothing else reads them.
[Collection(SharedDatabase.Name)]
public sealed class GroupOwnershipSemanticsTests(Database database)
{
    [Fact]
    public void CountsTheOccurrencesOfAnOuterValue()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Most = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .GroupBy(o => o.Quantity)
                    .OrderBy(g => g.Key)
                    .Select(g =>
                        g.Select(o => c.Id).GroupBy(v => v).Select(v => v.Count()).Max()
                    )
                    .FirstOrDefault(),
            })
        );
    }

    [Fact]
    public void CountsTheOccurrencesOfAConstant()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Number = g.Select(o => 1).GroupBy(v => v).Count(),
                    Most = g.Select(o => 1).GroupBy(v => v).Select(v => v.Count()).Max(),
                    Text = g.Select(o => "x")
                        .GroupBy(v => v)
                        .Select(v => v.Key)
                        .FirstOrDefault(),
                    Large = g.Where(o => o.Quantity > 2)
                        .Select(o => 1)
                        .GroupBy(v => v)
                        .Count(),
                })
        );
    }

    [Fact]
    public void AggregatesAnOuterValueForTheElementsOfAGroup()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Max = Orders.GroupBy(o => o.Status).Select(g => g.Max(o => c.Id)).Max(),
                Sum = Orders.GroupBy(o => o.Status).Select(g => g.Sum(o => c.Id)).Max(),
                Count = Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Count(o => c.Id > 1))
                    .Max(),
                Any = Orders.GroupBy(o => o.Status).Any(g => g.Any(o => c.Id > 1)),
                All = Orders.GroupBy(o => o.Status).All(g => g.All(o => c.Id > 1)),
                First = Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.OrderBy(o => o.Id).Select(o => c.Id).First())
                    .Max(),
                Second = Orders
                    .GroupBy(o => o.Status)
                    .Select(g =>
                        g.OrderBy(o => c.Id).Select(o => c.Id).ElementAtOrDefault(1)
                    )
                    .Max(),
                Distinct = Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Select(o => c.Id).Distinct().Count())
                    .Max(),
                Names = Orders.GroupBy(o => o.Status).Select(g => g.Count()).Max(),
            })
        );
    }

    // The aggregate alone made the outer query one row.
    [Fact]
    public void KeepsTheRowsOfAQueryWhoseValueIsAggregated()
    {
        database.AssertSameRows(
            Customers.Select(c =>
                Orders.GroupBy(o => o.Status).Select(g => g.Max(o => c.Id)).Max()
            )
        );
    }

    [Fact]
    public void AggregatesOuterElementsOfAGroup()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Sum = Orders.GroupBy(o => o.Status, o => c.Id).Select(g => g.Sum()).Max(),
                Kept = Orders
                    .GroupBy(o => o.Status, o => c.Id)
                    .Where(g => g.Min() > 1)
                    .Count(),
            })
        );
    }

    [Fact]
    public void KeepsTheRowsOfAQueryWhoseValueOrdersGroups()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Status = Orders
                    .OrderBy(o => c.Id)
                    .ThenBy(o => o.Id)
                    .GroupBy(o => o.Quantity)
                    .Select(g => g.Key)
                    .FirstOrDefault(),
            })
        );
    }

    [Fact]
    public void GroupsByAnOuterValue()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Number = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .GroupBy(o => c.Id + 1)
                    .Select(g => g.Key + g.Count())
                    .FirstOrDefault(),
                Sum = Orders
                    .GroupBy(o => c.Id + 1)
                    .Select(g => g.Sum(o => g.Key))
                    .FirstOrDefault(),
            })
        );
    }

    // The outer row is read in a subquery only, for the rows of a group and of a query.
    [Fact]
    public void AggregatesASubqueryOfAnOuterValue()
    {
        database.AssertSameRows(
            Customers.Select(c =>
                Orders
                    .GroupBy(o => o.Status)
                    .Select(g => g.Max(o => Customers.Count(x => x.Id < c.Id)))
                    .Max()
            )
        );
        database.AssertSameRows(
            Customers.Select(c => Orders.Max(o => Customers.Count(x => x.Id < c.Id)))
        );
    }

    // A key is read for each element of its own group only: that of a group of a
    // subquery in the selector is still one of GROUP BY.
    [Fact]
    public void ReadsTheKeyOfAnotherGroupInASubqueryForTheElementsOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Start = g.Max(o =>
                        Orders
                            .GroupBy(x => x.CreatedAt.Date)
                            .OrderBy(h => h.Key)
                            .Select(h =>
                                PostgreSqlTimeZone.FirstInstant(h.Key, "Europe/Paris")
                            )
                            .First()
                    ),
                    Half = g.Max(o =>
                        Orders
                            .GroupBy(x => x.Quantity + 1)
                            .OrderBy(h => h.Key)
                            .Select(h => PostgreSqlNumeric.Divide(h.Key, 2))
                            .First()
                    ),
                })
        );
    }
}
