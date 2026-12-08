using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// (decimal)x of a double is the decimal nearest to its exact value under .NET 11,
// 0.1000000000000000055511151231 for 0.1, where the cast of PostgreSQL keeps 15
// significant digits. The digits past the tenth place, which the comparison rounds
// to, are shown by a factor.
[Collection(SharedDatabase.Name)]
public sealed class ExactDecimalConversionSemanticsTests(Database database)
{
    [Fact]
    public void ConvertsDoublesToDecimalsAsDotNetDoes()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Weight < 100)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Tenth = (decimal)(o.Weight / 10) * 10_000_000_000_000_000m,
                    Third = (decimal)(o.Weight / 3) * 10_000_000_000_000_000m,
                    Single = (decimal)(float)(o.Weight / 3) * 10_000_000_000_000_000m,
                    Large = (decimal)(o.Weight * 1e18 / 3),
                    Small = (decimal)(o.Weight * 1e-20) * 100_000_000_000_000_000_000m,
                    Exact = (decimal)o.Weight,
                })
        );
    }

    [Fact]
    public void ConvertsAnAggregatedDoubleToADecimalAsDotNetDoes()
    {
        database.AssertSameRows(
            Orders
                .Where(o => o.Weight < 100)
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Largest = (decimal)g.Max(o => o.Weight / 3) * 10_000_000_000_000_000m,
                })
        );
    }

    [Fact]
    public void FiltersByADoubleConvertedToADecimal()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Weight < 100 && (decimal)(o.Weight / 10) > 0.25m)
                .OrderBy(o => o.Id)
                .Select(o => o.Id)
        );
    }

    // NaN and the infinities are no decimal.
    [Fact]
    public void FailsWhereTheDoubleIsNoNumber()
    {
        IQueryable<decimal> failing = Orders
            .Where(o => !(o.Weight < 100))
            .Select(o => (decimal)(o.Weight * 0));

        _ = Assert.Throws<OverflowException>(() =>
            new EnumerableQuery<decimal>(InMemory.Rewrite(failing.Expression)).ToList()
        );
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(new PostgreSqlQuery(failing.Expression).TextValue)
        );
        Assert.Contains(
            "too large or too small",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
