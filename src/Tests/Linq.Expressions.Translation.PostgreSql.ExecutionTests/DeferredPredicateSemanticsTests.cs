namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// LINQ to Objects evaluates the right operand of && and || only when it is reached,
// row by row. PostgreSQL promises no order for AND and OR: it reads the conjuncts of
// a filter, of a group filter and of a join apart, and one that reads no column
// before any row, so an operand that would fail does, though no row reaches it.
[Collection(SharedDatabase.Name)]
public sealed class DeferredPredicateSemanticsTests(Database database)
{
    [Fact]
    public void LeavesConjunctionOperandOfAFilterUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders.Where(o => o.Id < 0 && (one / zero) > 0),
            q => q.Count()
        );
    }

    [Fact]
    public void LeavesDisjunctionOperandOfAFilterUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Orders.Where(o => o.Id > 0 || (one / zero) > 0).Select(o => o.Id)
        );
    }

    [Fact]
    public void LeavesOperandUnevaluatedAfterEarlierConjuncts()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders
                .Where(o => o.IsPaid)
                .Where(o => o.Quantity > 1 && o.Id < 0 && (one / zero) > 0),
            q => q.Count()
        );
    }

    [Fact]
    public void LeavesOperandOfANestedConnectiveUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Orders
                .Where(o =>
                    ((o.Id < 0 && (one / zero) > 0) || o.IsPaid) && o.Quantity > 1
                )
                .Select(o => o.Id)
        );
    }

    // All is NOT EXISTS of the rows that fail the predicate: NOT (a OR b), which
    // PostgreSQL reads as the conjuncts NOT a and NOT b.
    [Fact]
    public void LeavesOperandOfAQuantifierUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Customers
                .Where(c => Orders.All(o => o.Id > 0 || (one / zero) > 0))
                .Select(c => c.Id)
        );
        database.AssertSameRows(
            Customers
                .Where(c => !Orders.Any(o => o.Id < 0 && (one / zero) > c.Id))
                .Select(c => c.Id)
        );
    }

    [Fact]
    public void LeavesOperandOfAGroupFilterUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g => g.Key < 0 && (one / zero) > 0)
                .Select(g => g.Key),
            q => q.Count()
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g => g.Count() > 0 || (one / zero) > 0)
                .Select(g => g.Key)
        );
    }

    [Fact]
    public void LeavesOperandOfAJoinConditionUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Customers.SelectMany(
                c =>
                    Orders.Where(o =>
                        o.CustomerId == c.Id && o.Id < 0 && (one / zero) > 0
                    ),
                (c, o) => new { c.Id, Order = o.Id }
            ),
            q => q.Count()
        );
    }

    [Fact]
    public void LeavesOperandOfACorrelatedSubqueryUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Count = Customers.Count(c => c.Id < 0 && (one / zero) > o.Id),
                Any = Customers.Any(c => c.Id < 0 && (one / zero) > o.Id),
                First = Customers
                    .Select(c => c.Id)
                    .FirstOrDefault(id => id < 0 && (one / zero) > o.Id),
            })
        );
    }

    [Fact]
    public void LeavesOperandInTheFilterOfAnAggregateUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Count = g.Count(x => x.Id < 0 && (one / zero) > 0),
                    Sum = g.Where(x => x.Id > 0 || (one / zero) > 0).Sum(x => x.Quantity),
                })
        );
    }

    // A subquery that reads no column of the query is computed before any row.
    [Fact]
    public void LeavesOperandThatHoldsAFailingSubqueryUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders.Where(o => o.Id < 0 && Customers.Count(c => (one / zero) > c.Id) > 0),
            q => q.Count()
        );
    }

    [Fact]
    public void LeavesOperandOfATerminalPredicateUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders,
            q => q.Count(o => o.Id < 0 && (one / zero) > 0)
        );
        database.AssertSameResult(Orders, q => q.All(o => o.Id > 0 || (one / zero) > 0));
        database.AssertSameResult(Orders, q => q.Any(o => o.Id < 0 && (one / zero) > 0));
    }

    [Fact]
    public void LeavesOperandWithNullableOperandsUnevaluated()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders.Where(o => o.Priority > 100 && (one / zero) > 0),
            q => q.Count()
        );
        database.AssertSameRows(
            Orders
                .Where(o => o.Priority == null || o.Priority < 100 || (one / zero) > 0)
                .Select(o => o.Id)
        );
    }
}
