namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// An aggregate of a value selected of groups is that of the values their Select reads,
// Max(g => g.Count()) that of Select(g => g.Count()).Max().
[Collection(SharedDatabase.Name)]
public sealed class GroupedAggregateSemanticsTests(Database database)
{
    [Fact]
    public void AggregatesTheValuesOfAGroupGroupedAgain()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Max = g.Select(o => o.Status).GroupBy(v => v).Max(v => v.Count()),
                    Min = g.Select(o => o.Status).GroupBy(v => v).Min(v => v.Count()),
                    Sum = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .Sum(v => v.Key * v.Count()),
                    Average = g.Select(o => o.Status)
                        .GroupBy(v => v)
                        .Average(v => v.Count()),
                    Any = g.Select(o => o.Status).GroupBy(v => v).Any(v => v.Count() > 1),
                    All = g.Select(o => o.Status).GroupBy(v => v).All(v => v.Count() > 1),
                    Count = g.Select(o => o.Status)
                        .GroupBy(v => v)
                        .Count(v => v.Count() > 1),
                    LongCount = g.Select(o => o.Status)
                        .GroupBy(v => v)
                        .LongCount(v => v.Count() > 1),
                    Kept = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .Where(v => v.Key > 2)
                        .Max(v => (int?)v.Count()),
                    None = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .Where(v => v.Key > 1000)
                        .Sum(v => v.Count()),
                    First = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderBy(v => v.Key)
                        .Take(1)
                        .Max(v => v.Count()),
                })
        );
    }

    [Fact]
    public void AggregatesTheGroupsOfAQuery()
    {
        database.AssertSameResult(
            Orders,
            q => q.GroupBy(o => o.Status).Max(g => g.Count())
        );
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Most = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .GroupBy(o => o.Status)
                    .Max(g => (int?)g.Count()),
                Largest = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .GroupBy(o => o.Status)
                    .Sum(g => g.Max(o => o.Total)),
                Outer = Orders.GroupBy(o => o.Status).Max(g => g.Count() + c.Id),
            })
        );
    }

    [Fact]
    public void AggregatesTheValuesOfAGroupJoinGrouped()
    {
        database.AssertSameRows(
            Customers.GroupJoin(
                Orders,
                c => c.Id,
                o => o.CustomerId,
                (c, orders) =>
                    new
                    {
                        c.Id,
                        Most = orders
                            .Select(o => o.Status)
                            .GroupBy(v => v)
                            .Max(v => (int?)v.Count()),
                    }
            )
        );
    }
}
