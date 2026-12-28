namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// A function of PostgreSqlNumeric names its operands in a subquery, which computes them
// as the SELECT around it does wherever the function is written: of a row, of a group,
// of a window function projected before it, of every row.
[Collection(SharedDatabase.Name)]
public sealed class NumericOperandSemanticsTests(Database database)
{
    [Fact]
    public void ReadsTheRow()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Root = PostgreSqlNumeric.Sqrt((o.Total * o.Total) + o.Quantity),
                    Share = PostgreSqlNumeric.Divide(o.Total, 7m),
                    Discount = o.Discount == null
                        ? (decimal?)null
                        : PostgreSqlNumeric.Divide(o.Discount.Value, 3m),
                    Nested = PostgreSqlNumeric.Round(
                        PostgreSqlNumeric.Sqrt(o.Quantity)
                            + PostgreSqlNumeric.Divide(o.Total, 3m)
                    ),
                })
        );
    }

    [Fact]
    public void IsNullWhereAnOperandIs()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Round = PostgreSqlNumeric.Round(o.Discount * o.Total),
                    Divide = PostgreSqlNumeric.Divide(o.Discount, 7m),
                    Other = PostgreSqlNumeric.Divide(7m, o.Discount + 1m) != o.Total,
                })
        );
    }

    [Fact]
    public void FiltersAndOrdersRows()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => PostgreSqlNumeric.Sqrt(Math.Abs(o.Total)) > 5m)
                .OrderByDescending(o => PostgreSqlNumeric.Divide(o.Total, o.Quantity + 1))
                .ThenBy(o => o.Id)
                .Select(o => o.Id)
        );
    }

    [Fact]
    public void ReadsAggregatesOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Root = PostgreSqlNumeric.Sqrt(g.Sum(o => Math.Abs(o.Total))),
                    Mean = PostgreSqlNumeric.Divide(g.Sum(o => o.Total), g.Count()),
                    Counted = PostgreSqlNumeric.Sqrt(g.LongCount()),
                    Paid = PostgreSqlNumeric.Sqrt(g.Count(o => o.IsPaid)),
                    Roots = PostgreSqlNumeric.Round(
                        g.Sum(o => PostgreSqlNumeric.Sqrt(Math.Abs(o.Total)))
                    ),
                    Ratio = PostgreSqlNumeric.Sqrt(
                        g.Sum(o => o.Total * o.Total),
                        g.Count()
                    ),
                })
        );
    }

    [Fact]
    public void ReadsAComputedKeyOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => new { Double = o.Quantity * 2, Late = o.PaidAt == null })
                .Select(g => new
                {
                    g.Key,
                    Root = PostgreSqlNumeric.Sqrt(
                        g.Key.Late ? g.Key.Double + 1 : g.Key.Double
                    ),
                    Sum = PostgreSqlNumeric.Round(
                        g.Sum(o => PostgreSqlNumeric.Divide(o.Total, g.Key.Double + 7))
                    ),
                })
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Discount * 2m)
                .Select(g => PostgreSqlNumeric.Divide(g.Key, 3m))
        );
    }

    // The standard deviation of a group from exact sums: the root of the exact ratio,
    // rounded once.
    [Fact]
    public void TakesTheRootOfARatioOfSums()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g =>
                    PostgreSqlNumeric.Sqrt(
                        (g.Count() * g.Sum(o => (decimal)o.Quantity * o.Quantity))
                            - (
                                g.Sum(o => (decimal)o.Quantity)
                                * g.Sum(o => (decimal)o.Quantity)
                            ),
                        (decimal)g.Count() * g.Count()
                    )
                )
        );
    }

    [Fact]
    public void RestrictsAndOrdersGroups()
    {
        database.AssertSameSequence(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g => PostgreSqlNumeric.Sqrt(g.Count()) > 1m)
                .OrderBy(g => PostgreSqlNumeric.Divide(g.Sum(o => o.Total), g.Count()))
                .ThenBy(g => g.Key)
                .Select(g => g.Key)
        );
    }

    [Fact]
    public void ReadsAProjectedGroup()
    {
        database.AssertSameSequence(
            Orders
                .GroupBy(o => o.CustomerId % 3)
                .Select(g => new { g.Key, Count = g.Count() })
                .Where(g => PostgreSqlNumeric.Sqrt(g.Key + g.Count) > 1m)
                .OrderBy(g => PostgreSqlNumeric.Sqrt(g.Key + 1))
                .Select(g => new { g.Key, Root = PostgreSqlNumeric.Sqrt(g.Count) })
        );
    }

    [Fact]
    public void ReadsAProjectedWindow()
    {
        database.AssertSameRows(
            Trees
                .Over(
                    Orders,
                    o => o.CustomerId,
                    rows => rows.OrderBy(o => o.Id),
                    null,
                    (o, w) =>
                        new
                        {
                            o.Id,
                            Number = w.RowNumber(),
                            Sum = w.Rows.Sum(row => row.Total),
                        }
                )
                .Select(o => new
                {
                    o.Id,
                    Mean = PostgreSqlNumeric.Divide(o.Sum, o.Number),
                })
        );
    }

    // The order given before the function is read keeps its keys, and those of ThenBy.
    [Fact]
    public void OrdersAProjectedWindow()
    {
        database.AssertSameSequence(
            Trees
                .Over(
                    Orders,
                    null,
                    rows => rows.OrderBy(o => o.Id),
                    null,
                    (o, w) =>
                        new
                        {
                            o.Id,
                            o.CustomerId,
                            Number = w.RowNumber(),
                        }
                )
                .OrderBy(o => o.Id)
                .OrderBy(o => o.CustomerId % 2)
                .ThenByDescending(o => PostgreSqlNumeric.Round(o.Number / 4))
        );
    }

    [Fact]
    public void ReadsAnAggregateOfEveryRow()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Root = PostgreSqlNumeric.Sqrt(
                    Orders.Sum(other => Math.Abs(other.Total)) + o.Id
                ),
            })
        );
    }

    [Fact]
    public void GroupsAndDistinguishesByTheValue()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => PostgreSqlNumeric.Sqrt(o.Quantity))
                .Select(g => new { g.Key, Count = g.Count() })
        );
        database.AssertSameRows(
            Orders.Select(o => PostgreSqlNumeric.Divide(o.Quantity, 3m)).Distinct()
        );
    }

    // The values of a group by a position computed of its other aggregates or of its
    // key, which the subquery reads as it does those.
    [Fact]
    public void ReadsTheValuesOfAGroupByPosition()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Median = PostgreSqlNumeric.Divide(
                        g.Select(o => o.Total)
                            .Order()
                            .ElementAtOrDefault((g.Count() - 1) / 2)
                            + g.Select(o => o.Total)
                                .Order()
                                .ElementAtOrDefault(g.Count() / 2),
                        2m
                    ),
                    Next = PostgreSqlNumeric.Divide(
                        g.OrderBy(o => o.Id)
                            .Select(o => o.Total)
                            .ElementAtOrDefault(g.Count(o => o.IsPaid)),
                        3m
                    ),
                })
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Quantity % 3)
                .Select(g =>
                    PostgreSqlNumeric.Divide(
                        g.Select(o => o.Total).Order().ElementAtOrDefault(g.Key),
                        3m
                    )
                )
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Quantity % 3)
                .Select(g =>
                    g.Select(o => o.Total)
                        .Order()
                        .ElementAtOrDefault((int)PostgreSqlNumeric.Round(g.Key + 1m))
                )
        );
    }

    [Fact]
    public void ReadsTheValuesOfAGroupCounted()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Share = PostgreSqlNumeric.Divide(
                        g.Select(o => o.Quantity)
                            .GroupBy(v => v)
                            .OrderByDescending(v => v.Count())
                            .Select(v => v.Count())
                            .FirstOrDefault(),
                        g.Count()
                    ),
                    Computed = PostgreSqlNumeric.Divide(
                        g.Select(o => o.Quantity)
                            .GroupBy(v => v % 2)
                            .OrderByDescending(v => v.Key + v.Count())
                            .Select(v => v.Key + v.Count())
                            .FirstOrDefault(),
                        7m
                    ),
                    Inner = g.Select(o => o.Quantity)
                        .GroupBy(v => v % 2)
                        .OrderByDescending(v =>
                            PostgreSqlNumeric.Divide(v.Key + v.Count(), 7m)
                        )
                        .Select(v => PostgreSqlNumeric.Divide(v.Key + v.Count(), 7m))
                        .FirstOrDefault(),
                })
        );
    }

    [Fact]
    public void ReadsTheValuesOfAProjectedFrame()
    {
        database.AssertSameRows(
            Trees
                .Over(
                    Orders,
                    o => o.CustomerId,
                    rows => rows.OrderBy(o => o.Id),
                    null,
                    (o, w) =>
                        new
                        {
                            o.Id,
                            Second = w
                                .Rows.Select(row => row.Total)
                                .Order()
                                .ElementAtOrDefault(1),
                            Values = w.Rows.Select(row => row.Quantity).ToArray(),
                        }
                )
                .Select(o => new
                {
                    o.Id,
                    Second = PostgreSqlNumeric.Divide(o.Second, 3m),
                    Share = PostgreSqlNumeric.Divide(
                        o.Values.GroupBy(v => v)
                            .OrderByDescending(v => v.Count())
                            .Select(v => v.Count())
                            .FirstOrDefault(),
                        o.Values.Length
                    ),
                })
        );
    }

    [Fact]
    public void RoundsToComputedDigits()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Rounded = Math.Round(PostgreSqlNumeric.Divide(o.Total, 7m), o.Id % 5),
                Read = PostgreSqlNumeric.Divide(
                    Math.Round(o.Total * 0.125m, o.Id % 5),
                    7m
                ),
            })
        );
    }

    [Fact]
    public void ReadsAProjectedWindowBesideAFirstInstant()
    {
        database.AssertSameRows(
            Trees
                .Over(
                    Orders,
                    null,
                    rows => rows.OrderBy(o => o.Id),
                    null,
                    (o, w) => new { o.CreatedAt, Number = w.RowNumber() }
                )
                .Select(o => new
                {
                    Third = PostgreSqlNumeric.Divide(o.Number, 3m),
                    First = PostgreSqlTimeZone.FirstInstant(
                        o.CreatedAt,
                        o.Number > 2 ? "Europe/Berlin" : "UTC"
                    ),
                })
        );
    }
}
