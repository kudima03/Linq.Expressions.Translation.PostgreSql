namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// A filter on a nullable column that an index on the column serves: equal to a
// constant, in a range, and read through a conditional that is NULL where the column
// is and the column otherwise. Each plan is taken where a sequential scan is the last
// resort, so that it shows whether the index can be used at all.
[Collection(SharedDatabase.Name)]
public sealed class IndexedFilterSemanticsTests(Database database)
{
    private static readonly DateTime Moment = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ComparisonOfANullableColumnWithAConstantUsesAnIndexOnTheColumn()
    {
        string plan = IndexedPlan(
            "Order",
            "Priority",
            Orders.Where(o => o.Priority == 1).Select(o => o.Id)
        );

        Assert.Contains("Index Cond", plan, StringComparison.Ordinal);
    }

    // As a value, and negated, the comparison is false and true where the column is
    // NULL, as in C#.
    [Fact]
    public void ReadsAComparisonOfANullableColumnWithAConstantAsAValue()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Equal = o.Priority == 1,
                Unequal = !(o.Priority == 1),
            })
        );
        database.AssertSameRows(Orders.Where(o => !(o.Priority == 1)).Select(o => o.Id));
        database.AssertSameRows(
            Orders.Where(o => o.Priority == 1 || o.IsGift == true).Select(o => o.Id)
        );
    }

    [Fact]
    public void ComparisonOfAGuardedColumnUsesAnIndexOnTheColumn()
    {
        string plan = IndexedPlan(
            "Reading",
            "CheckedAt",
            Readings
                .Where(r =>
                    (
                        r.CheckedAt == null
                            ? null
                            : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                    ) == Moment
                )
                .Select(r => r.Id)
        );

        Assert.Contains("Index", plan, StringComparison.Ordinal);
    }

    [Fact]
    public void RangeOfAGuardedColumnUsesAnIndexOnTheColumn()
    {
        string plan = IndexedPlan(
            "Reading",
            "CheckedAt",
            Readings
                .Select(r => new
                {
                    r.Id,
                    At = r.CheckedAt == null
                        ? null
                        : (DateTime?)
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                })
                .Where(x => x.At >= Moment && x.At < Moment.AddDays(1))
                .Select(x => x.Id)
        );

        Assert.Contains("Index Cond", plan, StringComparison.Ordinal);
    }

    // The plan of the statement where the column is indexed and a sequential scan is
    // the last resort.
    private string IndexedPlan<T>(string table, string column, IQueryable<T> query)
    {
        ResultSet plan = database.Query(
            $"CREATE INDEX IF NOT EXISTS \"{table}_{column}\" ON \"{table}\" (\"{column}\"); "
                + "SET enable_seqscan = off; "
                + "EXPLAIN "
                + new PostgreSqlQuery(query.Expression).TextValue
        );
        return string.Join('\n', plan.Rows.Select(row => (string)row[0]!));
    }
}
