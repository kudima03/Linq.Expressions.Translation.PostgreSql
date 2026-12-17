using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// Statements PostgreSQL rejects or a translation that fails before any row is read:
// a NULL or a text literal without a type, a conditional key of a group dissolved
// into the conditional that reads it, the first element of a group ordered by a
// boolean, DISTINCT ON without columns, one subquery read twice, a collation
// mismatch with an ordinal extreme, operations on constants evaluated while the
// statement is written and a long constant written as an integer.
[Collection(SharedDatabase.Name)]
public sealed class StatementIssueSemanticsTests(Database database)
{
    [Fact]
    public void AddsToANullReadByAnOrderedFirst()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Sum = Orders.OrderBy(x => x.Id).Select(x => (long?)null).First()
                    + o.Points,
            })
        );
    }

    [Fact]
    public void CoalescesANullReadByAnOrderedFirst()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Flag = Orders.OrderBy(x => x.Id).Select(x => (bool?)null).First()
                    ?? o.IsPaid,
            })
        );
    }

    [Fact]
    public void ComparesANullReadByAnOrderedFirst()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Same = Orders.OrderBy(x => x.Id).Select(x => (long?)null).First()
                    == o.Points,
            })
        );
    }

    [Fact]
    public void ReadsANullByAnOrderedFirst()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                None = Orders.OrderBy(x => x.Id).Select(x => (long?)null).First(),
            })
        );
    }

    [Fact]
    public void ReadsATextConstantAsTheFirstOfAnOrderedGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    First = g.OrderBy(o => o.Id).Select(o => "x").First(),
                    Last = g.OrderBy(o => o.Id).Select(o => "y").Last(),
                })
        );
    }

    [Fact]
    public void ReadsANullConstantAsTheFirstOfAnOrderedGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    First = g.OrderBy(o => o.Id).Select(o => (long?)null).First(),
                    Last = g.OrderBy(o => o.Id).Select(o => (string?)null).Last(),
                })
        );
    }

    [Fact]
    public void ReadsAColumnAsTheFirstOfAnOrderedGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    First = g.OrderBy(o => o.Id).Select(o => o.Number).First(),
                })
        );
    }

    [Fact]
    public void LeadsATextConstantWithoutADefault()
    {
        database.AssertSameRows(
            Trees.Over(
                Orders,
                null,
                rows => rows.OrderBy(o => o.Id),
                null,
                (o, w) => new { o.Id, Next = w.Lead(x => "a", 1, null) }
            )
        );
    }

    [Fact]
    public void LagsATextConstantWithADefaultAndANullWithout()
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
                        Previous = w.Lag(x => "a", 1, "b"),
                        None = w.Lead(x => (string?)null, 1, null),
                    }
            )
        );
    }

    [Fact]
    public void SubtractsAGroupKeyThatIsANullConstant()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => (long?)null)
                .Select(g => new { Difference = g.Key - g.Key })
        );
    }

    [Fact]
    public void ReadsAGroupKeyThatIsANullConstant()
    {
        database.AssertSameRows(
            Orders.GroupBy(o => (long?)null).Select(g => new { g.Key, Count = g.Count() })
        );
    }

    [Fact]
    public void SubtractsFromAPagedDistinctQueryWithANullColumn()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { A = (int?)null, o.Id })
                .DistinctBy(x => x.Id)
                .OrderBy(x => x.Id)
                .Skip(1)
                .Take(2)
                .Except(Orders.Select(o => new { A = (int?)o.Quantity, o.Id }))
        );
    }

    [Fact]
    public void SubtractsFromAQueryWithANullColumn()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { A = (int?)null, o.Id })
                .Except(Orders.Select(o => new { A = (int?)o.Quantity, o.Id }))
        );
    }

    // ERROR: column "t0.Quantity" must appear in the GROUP BY clause or be used in an
    // aggregate function.
    [Fact]
    public void ReadsAConditionalGroupKeyInTheElseBranchOfAConditional()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Quantity == 5 ? null : (int?)o.Quantity)
                .Select(g => new { Value = g.Key == 1 ? null : g.Key })
        );
    }

    [Fact]
    public void ReadsAConditionalGroupKeyInTheThenBranchOfAConditional()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Quantity == 5 ? null : (int?)o.Quantity)
                .Select(g => new { Value = g.Key == 1 ? g.Key : null })
        );
    }

    // ERROR: column "t0.PaidAt" must appear in the GROUP BY clause or be used in an
    // aggregate function: the instant was read through the key.
    [Fact]
    public void ReadsAUtcGroupKeyAsAnInstant()
    {
        database.AssertSameRows(
            Orders
                .Where(o => o.PaidAt != null)
                .GroupBy(o => o.PaidAt!.Value.UtcDateTime)
                .Select(g => new
                {
                    g.Key,
                    Offset = (DateTimeOffset)g.Key,
                    Count = g.Count(),
                })
        );
    }

    [Fact]
    public void ReadsAGuardedUtcGroupKeyAsAnInstant()
    {
        database.AssertSameRows(
            Orders
                .Where(o => o.PaidAt != null)
                .GroupBy(o => (DateTime?)o.PaidAt!.Value.UtcDateTime)
                .Select(g => new
                {
                    Offset = (DateTimeOffset?)(g.Key == null ? null : g.Key.Value),
                    Count = g.Count(),
                })
        );
    }

    // ERROR: function max(boolean) does not exist.
    [Fact]
    public void GroupsRowsOrderedByABoolean()
    {
        database.AssertSameSequence(
            Orders
                .OrderByDescending(o => o.IsPaid)
                .ThenBy(o => o.Id)
                .Take(6)
                .GroupBy(o => o.Quantity)
                .Select(g => new { g.Key, Count = g.Count() })
        );
    }

    // ERROR: function min(boolean) does not exist.
    [Fact]
    public void GroupsRowsOrderedAscendingByABoolean()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.IsPaid)
                .ThenBy(o => o.Id)
                .Take(6)
                .GroupBy(o => o.Quantity)
                .Select(g => new { g.Key, Count = g.Count() })
        );
    }

    // ERROR: function min(uuid) does not exist.
    [Fact]
    public void GroupsRowsOrderedByAGuid()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.TrackingId)
                .ThenBy(o => o.Id)
                .Take(6)
                .GroupBy(o => o.Quantity)
                .Select(g => new { g.Key, Count = g.Count() })
        );
    }

    [Fact]
    public void GroupsRowsOrderedByANullableBooleanOrANumber()
    {
        database.AssertSameSequence(
            Orders
                .OrderByDescending(o => o.IsGift)
                .ThenBy(o => o.Id)
                .Take(6)
                .GroupBy(o => o.Quantity)
                .Select(g => new { g.Key, Count = g.Count() })
        );
        database.AssertSameSequence(
            Orders
                .OrderByDescending(o => o.Points)
                .ThenBy(o => o.Id)
                .Take(6)
                .GroupBy(o => o.Quantity)
                .Select(g => new { g.Key, Count = g.Count() })
        );
    }

    // ERROR: syntax error at or near "FROM" (SELECT DISTINCT ON (..)  FROM).
    [Fact]
    public void CountsAPagedDistinctQueryOfNoColumns()
    {
        database.AssertSameResult(
            Orders,
            q => q.Select(o => new { }).DistinctBy(x => 5).Skip(2).Count()
        );
    }

    // ERROR: syntax error at or near "FROM" (SELECT DISTINCT ON (..)  FROM).
    [Fact]
    public void CountsAPagedDistinctQueryOfNoColumnsInAProjection()
    {
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Count = Orders.Select(o => new { }).DistinctBy(x => 5).Skip(1).Count(),
            })
        );
    }

    // ERROR: syntax error at or near "FROM" (SELECT DISTINCT ON (..)  FROM).
    [Fact]
    public void CountsAPagedQueryOfNoColumnsDistinctByAColumn()
    {
        database.AssertSameResult(
            Orders,
            q => q.DistinctBy(o => o.Quantity).Select(o => new { }).Skip(2).Count()
        );
    }

    // ERROR: syntax error at or near "FROM" (SELECT DISTINCT  FROM).
    [Fact]
    public void CountsADistinctQueryOfNoColumns()
    {
        database.AssertSameResult(Orders, q => q.Select(o => new { }).Distinct().Count());
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Count = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .Select(o => new { })
                    .Distinct()
                    .Count(),
            })
        );
    }

    // ERROR: syntax error at or near "FROM", or each UNION query must have the same
    // number of columns.
    [Fact]
    public void CombinesADistinctQueryOfNoColumns()
    {
        database.AssertSameResult(
            Orders,
            q =>
                q.Select(o => new { })
                    .Distinct()
                    .Concat(Orders.Select(o => new { }))
                    .Count()
        );
        database.AssertSameResult(
            Orders,
            q =>
                q.Select(o => new { })
                    .DistinctBy(x => 5)
                    .Union(Orders.Select(o => new { }))
                    .Count()
        );
        database.AssertSameResult(
            Orders,
            q =>
                q.Select(o => new { })
                    .Intersect(Orders.Select(o => new { }).Distinct())
                    .Count()
        );
    }

    [Fact]
    public void CountsAPagedDistinctQueryOfConstants()
    {
        database.AssertSameResult(
            Orders,
            q =>
                q.Select(o => new { A = 5, B = 0 })
                    .DistinctBy(x => x.A)
                    .OrderBy(x => x.B)
                    .Skip(2)
                    .Count()
        );
        database.AssertSameResult(
            Orders,
            q =>
                q.Select(o => new { A = 5, B = 0 })
                    .DistinctBy(x => x.A)
                    .OrderBy(x => x.B)
                    .Skip(2)
                    .Select(x => new { })
                    .Count()
        );
    }

    [Fact]
    public void CountsAPagedQueryOfNoColumns()
    {
        database.AssertSameResult(Orders, q => q.Select(o => new { }).Skip(2).Count());
    }

    // ERROR: missing FROM-clause entry for table "t1": the column read from the
    // outer row after the subquery takes the alias of the subquery.
    [Fact]
    public void ReadsOneQueryAsRowsAndByAnOrderedFirstThroughOneParameter()
    {
        IQueryable<int> sums = Orders.Select(o => o.Quantity + 0);

        database.AssertSameRows(
            SharingParameter(
                sums.Select(s => new
                {
                    Least = sums.OrderBy(y => y).Select(y => 7L).First(),
                    Value = s,
                })
            )
        );
    }

    // ERROR: missing FROM-clause entry for table "t1", the alias of the rows the
    // collection of SelectMany was bound to.
    [Fact]
    public void ReadsOneQueryAsRowsAndFlattenedThroughOneParameter()
    {
        IQueryable<int> sums = Orders.Select(o => o.Quantity + 0);

        database.AssertSameRows(
            SharingParameter(
                sums.Select(s => new
                {
                    Count = sums.SelectMany(y => sums.Where(z => z > y)).Count(),
                    Value = s,
                })
            )
        );
    }

    // The quantity of the outer row read after a lambda that declares the parameter
    // of the outer row was taken for the quantity of each row of the window, the
    // sum of all of them, as the lambda of Sum was taken to read no outer row.
    [Fact]
    public void SumsTheOuterRowAfterALambdaThatDeclaresItsParameter()
    {
        database.AssertSameRows(
            SharingParameter(
                Orders.Select(s => new
                {
                    s.Id,
                    Sum = Orders
                        .Select(o => o.Quantity)
                        .Sum(q => Orders.Count(y => y.Id > 1) + s.Quantity),
                })
            )
        );
    }

    // NotSupportedException: The expression node 'Parameter' is not supported: the
    // level read after a nested recursion whose step declares its parameter.
    [Fact]
    public void WalksTheLevelAfterANestedStepThatDeclaresItsParameter()
    {
        Expression<Func<IQueryable<int>, IQueryable<int>>> step = level =>
            PostgreSqlRecursion
                .WithRecursive(
                    Employees.Select(x => x.Id),
                    inner => inner.Where(x => x < 0)
                )
                .Join(Employees, id => id, e => e.Id, (id, e) => e)
                .Join(level, e => e.ManagerId, id => id, (e, id) => e.Id);

        database.AssertSameRows(
            Trees.WithRecursive(
                Employees.Where(e => e.ManagerId == null).Select(e => e.Id),
                (Expression<Func<IQueryable<int>, IQueryable<int>>>)
                    new ParameterSharing(step.Parameters[0]).Visit(step)
            )
        );
    }

    // The group of a GroupJoin is filtered when it is aggregated or flattened, after
    // its selector: the outer row its filter reads stays bound.
    [Fact]
    public void FiltersTheGroupOfAGroupJoinByTheOuterRowAfterItsSelector()
    {
        database.AssertSameRows(
            Customers
                .GroupJoin(
                    Orders,
                    c => c.Id,
                    o => o.CustomerId,
                    (c, g) => new { c.Id, Orders = g.Where(o => o.Quantity > c.Id) }
                )
                .Select(x => new { x.Id, Count = x.Orders.Count() })
        );
        database.AssertSameRows(
            Customers
                .GroupJoin(
                    Orders,
                    c => c.Id,
                    o => o.CustomerId,
                    (c, g) => new { c.Id, Orders = g.Where(o => o.Quantity > c.Id) }
                )
                .SelectMany(x => x.Orders, (x, o) => new { x.Id, o.Quantity })
        );
    }

    [Fact]
    public void ReadsTheRowBeforeAnOrderedFirstOfTheSameQueryThroughOneParameter()
    {
        IQueryable<int> sums = Orders.Select(o => o.Quantity + 0);

        database.AssertSameRows(
            SharingParameter(
                sums.Select(s => new
                {
                    Value = s,
                    Least = sums.OrderBy(y => y).Select(y => 7L).First(),
                })
            )
        );
    }

    [Fact]
    public void ReadsOneQueryAsRowsAndByAnOrderedFirst()
    {
        IQueryable<int> sums = Orders.Select(o => o.Quantity + 0);

        database.AssertSameRows(
            sums.Select(s => new
            {
                Least = sums.OrderBy(y => y).Select(y => 7L).First(),
                Value = s,
            })
        );
    }

    [Fact]
    public void ComparesWithTheLeastOfAGroupInTheCCollation()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g =>
                    PostgreSqlCollation.C.Compare(
                        "B",
                        g.Select(o => o.Number).Min(PostgreSqlCollation.C)
                    ) < 0
                )
                .Select(g => g.Key)
        );
    }

    [Fact]
    public void ComparesOrdinallyWithTheGreatestOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g =>
                    string.CompareOrdinal(
                        "B",
                        g.Select(o => o.Number).Max(StringComparer.Ordinal)
                    ) < 0
                )
                .Select(g => g.Key)
        );
    }

    [Fact]
    public void ComparesOrdinallyWithTheLeastOfAnArray()
    {
        database.AssertSameRows(
            Orders
                .Where(o =>
                    string.CompareOrdinal(
                        "B",
                        new[] { o.Number, "C" }.Min(StringComparer.Ordinal)
                    ) < 0
                )
                .Select(o => o.Id)
        );
    }

    [Fact]
    public void ComparesAnOrdinalExtremeOnTheLeft()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g =>
                    PostgreSqlCollation.C.Compare(
                        g.Select(o => o.Number).Min(PostgreSqlCollation.C),
                        "B"
                    ) > 0
                )
                .Select(g => g.Key)
        );
        database.AssertSameRows(
            Orders
                .Where(o =>
                    string.CompareOrdinal(
                        new[] { o.Number, "C" }.Min(StringComparer.Ordinal),
                        "B"
                    ) > 0
                )
                .Select(o => o.Id)
        );
    }

    [Fact]
    public void EquatesOrdinallyWithTheGreatestOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g =>
                    PostgreSqlCollation.C.Compare(
                        "A-002",
                        g.Select(o => o.Number).Max(PostgreSqlCollation.C)
                    ) != 0
                )
                .Select(g => g.Key)
        );
    }

    [Fact]
    public void ComparesOrdinallyWithDecodedText()
    {
        database.AssertSameRows(
            Attachments.Select(a => new
            {
                a.Id,
                After = string.CompareOrdinal(a.Name, Encoding.UTF8.GetString(a.Content))
                    > 0,
                Other = PostgreSqlCollation.C.Compare(
                    a.Name,
                    Encoding.UTF8.GetString(a.Content)
                ) != 0,
            })
        );
    }

    [Fact]
    public void JoinsDistinctValuesInOrdinalOrderWithDecodedSeparator()
    {
        database.AssertSameRows(
            Attachments
                .GroupBy(a => a.Content)
                .Select(g =>
                    string.Join(
                        Encoding.UTF8.GetString(g.Key),
                        g.Select(a => a.Name)
                            .Distinct()
                            .OrderBy(n => n, StringComparer.Ordinal)
                    )
                )
        );
    }

    [Fact]
    public void ProjectsADivisionOfConstantsByZeroThatNoRowReaches()
    {
        database.AssertSameResult(
            Orders,
            q =>
                q.Where(o => o.Id == 99)
                    .Select(
                        Projected<decimal>(Expression.Divide(Constant(1m), Constant(0m)))
                    )
                    .FirstOrDefault()
        );
    }

    [Fact]
    public void ProjectsACheckedOverflowOfConstantsThatNoRowReaches()
    {
        database.AssertSameResult(
            Orders,
            q =>
                q.Where(o => o.Id == 99)
                    .Select(
                        Projected<long>(
                            Expression.MultiplyChecked(
                                Constant(long.MaxValue),
                                Constant(2L)
                            )
                        )
                    )
                    .FirstOrDefault()
        );
    }

    [Fact]
    public void ProjectsACheckedNegationOfTheIntegerMinimumThatNoRowReaches()
    {
        database.AssertSameResult(
            Orders,
            q =>
                q.Where(o => o.Id == 99)
                    .Select(
                        Projected<int>(Expression.NegateChecked(Constant(int.MinValue)))
                    )
                    .FirstOrDefault()
        );
    }

    [Fact]
    public void FiltersByADivisionByZeroAfterAFilterNoRowPasses()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameResult(
            Orders,
            q => q.Where(o => o.Id == 99).Where(o => (one / zero) > 0).Count()
        );
    }

    [Fact]
    public void CountsByADivisionByZeroAfterAFilterOfAGroupNoRowPasses()
    {
        int one = 1;
        int zero = 0;

        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Count = g.Where(o => o.Id == 99).Count(o => (one / zero) > 0),
                })
        );
    }

    [Fact]
    public void ProjectsADivisionOfConstantsByZeroInABranchNoRowReaches()
    {
        ParameterExpression order = Expression.Parameter(typeof(Order), "o");
        Expression<Func<Order, decimal>> selector = Expression.Lambda<
            Func<Order, decimal>
        >(
            Expression.Condition(
                Expression.Property(order, nameof(Order.IsPaid)),
                Expression.Divide(Constant(1m), Constant(0m)),
                Constant(0m)
            ),
            order
        );

        database.AssertSameResult(
            Orders,
            q => q.Where(o => o.Id == 99).Select(selector).FirstOrDefault()
        );
    }

    [Fact]
    public void MultipliesALongGroupKeyConstant()
    {
        database.AssertSameRows(
            Orders.GroupBy(o => 100000L).Select(g => new { Product = g.Key * g.Key })
        );
    }

    [Fact]
    public void MultipliesALongConstantColumnOfADerivedQuery()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { K = 100000L, o.Id })
                .OrderBy(x => x.Id)
                .Take(3)
                .Select(x => new { x.Id, Product = x.K * x.K })
        );
    }

    [Fact]
    public void MultipliesALongGroupKeyConstantWithinTheIntegerRange()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => 1000L)
                .Select(g => new { Product = g.Key * g.Key, Count = g.Key * g.Count() })
        );
    }

    [Fact]
    public void MultipliesALongConstantColumnOfADistinctQuery()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { K = 100000L, o.Id })
                .DistinctBy(x => x.Id)
                .OrderBy(x => x.Id)
                .Skip(1)
                .Select(x => new { x.Id, Product = x.K * x.K })
        );
    }

    [Fact]
    public void MultipliesLongConstantsReadByOrderedFirst()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Product = Orders.OrderBy(x => x.Id).Select(x => 100000L).First()
                    * Orders.OrderBy(x => x.Id).Select(x => 100000L).First(),
            })
        );
    }

    [Fact]
    public void MultipliesLongConstantsOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Greatest = g.Max(o => 100000L) * g.Max(o => 100000L),
                    First = g.OrderBy(o => o.Id).Select(o => 100000L).First() * 100000L,
                })
        );
    }

    [Fact]
    public void MultipliesConditionalsOfLongConstants()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Product = (o.IsPaid ? 100000L : 200000L) * (o.IsPaid ? 300000L : 400000L),
            })
        );
    }

    [Fact]
    public void ShiftsALongGroupKeyConstant()
    {
        database.AssertSameRows(
            Orders.GroupBy(o => 100000L).Select(g => new { Shifted = g.Key << 20 })
        );
    }

    [Fact]
    public void AddsUnsignedGroupKeyConstants()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => 2000000000u)
                .Select(g => new { Sum = g.Key + g.Key, Product = (ulong)g.Key * g.Key })
        );
    }

    [Fact]
    public void MultipliesLongConstantsOfConcatenatedQueries()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { K = 100000L })
                .Concat(Orders.Select(o => new { K = 200000L }))
                .Select(x => new { Product = x.K * x.K })
        );
    }

    // A double constant is a numeric literal, exact where a double rounds: 0.1 * 3.0
    // is 0.30000000000000004 in .NET.
    [Fact]
    public void MultipliesADoubleConstantColumnOfADerivedQuery()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { K = 0.1, o.Id })
                .OrderBy(x => x.Id)
                .Take(3)
                .Select(x => new
                {
                    x.Id,
                    Product = x.K * 3.0,
                    Exact = x.K * 3.0 == 0.3,
                })
        );
    }

    [Fact]
    public void SumsADoubleConstantOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Sum = g.Sum(o => 0.1),
                    Mean = g.Average(o => 0.1),
                    Product = g.Max(o => 0.1) * 3.0,
                    Exact = g.Max(o => 0.1) * 3.0 == 0.3,
                })
        );
    }

    [Fact]
    public void JoinsTheDistinctValuesOfATextConstantOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Joined = string.Join(
                        ",",
                        g.OrderBy(o => o.Id).Select(o => "x").Distinct()
                    ),
                })
        );
    }

    [Fact]
    public void ReadsACharConstantAsTheFirstOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    First = g.OrderBy(o => o.Id).Select(o => 'c').First(),
                })
        );
    }

    [Fact]
    public void ReadsANullConstantAsTheLastOfAGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Last = g.OrderBy(o => o.Id).Select(o => (bool?)null).LastOrDefault(),
                })
        );
    }

    [Fact]
    public void FindsAValueAmongNullConstants()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Found = Orders.Select(x => (int?)null).Contains(o.Quantity),
            })
        );
    }

    [Fact]
    public void AddsToANullColumnOfAPagedDistinctQuery()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { N = (int?)null, o.Id })
                .Distinct()
                .OrderBy(x => x.Id)
                .Skip(1)
                .Select(x => new { x.Id, Sum = x.N + 1 })
        );
    }

    [Fact]
    public void AddsToADistinctNullConstant()
    {
        database.AssertSameRows(
            Orders.Select(o => (int?)null).Distinct().Select(x => x + 1)
        );
    }

    [Fact]
    public void AddsToANullColumnOfALateralQuery()
    {
        database.AssertSameRows(
            Customers
                .SelectMany(c =>
                    Orders
                        .Where(o => o.CustomerId == c.Id)
                        .Select(o => new { N = (int?)null, o.Id })
                        .Take(1)
                )
                .Select(x => new { x.Id, Sum = x.N + 1 })
        );
    }

    [Fact]
    public void SumsANullColumnOfAJoinedGroup()
    {
        database.AssertSameRows(
            Customers.GroupJoin(
                Orders.Select(o => new { o.CustomerId, N = (int?)null }).Distinct(),
                c => c.Id,
                x => x.CustomerId,
                (c, xs) => new { c.Id, Sum = xs.Sum(x => x.N) }
            )
        );
    }

    [Fact]
    public void AddsToANullColumnOfAJoinedPagedQuery()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { N = (int?)null, o.Id })
                .OrderBy(x => x.Id)
                .Take(3)
                .Join(
                    Orders,
                    x => x.Id,
                    o => o.Id,
                    (x, o) => new { o.Id, Sum = x.N + o.Quantity }
                )
        );
    }

    [Fact]
    public void AddsToNullConstantsOfConcatenatedQueries()
    {
        database.AssertSameRows(
            Orders
                .Select(o => new { N = (decimal?)null, o.Id })
                .Concat(Orders.Select(o => new { N = (decimal?)null, o.Id }))
                .Select(x => new { x.Id, Sum = x.N + 1m })
        );
    }

    [Fact]
    public void MultipliesNullConstantsOfConcatenatedPagedQueries()
    {
        database.AssertSameRows(
            Orders
                .Select(o => (int?)null)
                .Take(3)
                .Concat(Orders.Select(o => (int?)null).Take(2))
                .Select(x => x * 2)
        );
    }

    private static ConstantExpression Constant<T>(T value)
    {
        return Expression.Constant(value, typeof(T));
    }

    private static Expression<Func<Order, T>> Projected<T>(Expression body)
    {
        return Expression.Lambda<Func<Order, T>>(
            body,
            Expression.Parameter(typeof(Order), "o")
        );
    }

    // The same query with one parameter for every lambda over its element, as a tree
    // a rewriter builds: the inner lambdas shadow the outer one.
    private static IQueryable<T> SharingParameter<T>(IQueryable<T> query)
    {
        MethodCallExpression select = (MethodCallExpression)query.Expression;
        ParameterExpression shared = (
            (LambdaExpression)((UnaryExpression)select.Arguments[1]).Operand
        ).Parameters[0];
        return query.Provider.CreateQuery<T>(
            new ParameterSharing(shared).Visit(query.Expression)
        );
    }

    private sealed class ParameterSharing(ParameterExpression shared) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node.Type == shared.Type ? shared : node;
        }
    }
}
