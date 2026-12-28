#pragma warning disable CA1861 // the constant arrays are the sources under test

using System.Globalization;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The decimals of a result as a client reads them. A numeric has as many places as
// it is computed with, zeros included, and a client reads no more digits into a
// System.Decimal than it holds: Npgsql fails with an OverflowException or an
// IndexOutOfRangeException. What is computed inside the statement stays exact, and a
// value of too many places is fitted to a decimal, or its zeros trimmed, only where it
// leaves the statement. Decimals compare to 10 places in Canonical, so the values are
// compared here as they are.
[Collection(SharedDatabase.Name)]
public sealed class DecimalResultSemanticsTests(Database database)
{
    private static readonly decimal[] Wide =
    [
        12345678901234.56789012345678m,
        -12345678901234.56789012345678m,
        12345678901234567890.5m,
        1234567890123456789012345678.5m,
        decimal.MaxValue,
        0.0000000000000000000000000001m,
        9.999999999999999999999999999m,
        0m,
    ];

    // Two values of the places a numeric(38, 20) column has.
    private static readonly (int Key, decimal X, decimal Y)[] Placed =
    [
        (1, 1.00000000000000000000m, 2.50000000000000000000m),
        (1, 0.11111111111111100000m, 0.11111111111111100000m),
        (2, 12.34567890123456789012m, 0.98765432109876543210m),
        (2, 0.00000000000000000000m, 3.00000000000000000000m),
        (3, -7.00000000000000000001m, 1234.56789012345678901234m),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(9)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(27)]
    [InlineData(28)]
    public void ReadsAValueRoundedToDigits(int digits)
    {
        IQueryable<decimal> source = Wide.AsQueryable();

        AssertSameValues(
            source.Select(x => Math.Round(x, digits, MidpointRounding.AwayFromZero))
        );
        AssertSameValues(source.Select(x => Math.Round(x, digits)));
        AssertSameValues(
            source.Select(x => Math.Round(x, digits, MidpointRounding.ToEven))
        );
        AssertSameValues(
            source.Select(x => (decimal?)Math.Round(x, digits)).Where(x => x > 1m)
        );
    }

    // Whatever reads the rounded value reads its zeros too.
    [Fact]
    public void ReadsARoundedValueThroughWhatReadsIt()
    {
        IQueryable<decimal> source = Wide.AsQueryable().Where(x => x < 1e20m);
        IQueryable<decimal> rounded = source.Select(x => Math.Round(x, 16));

        AssertSameValues(rounded.Distinct().OrderByDescending(x => x));
        AssertSameValues(rounded.OrderBy(x => x).Take(3).Where(x => x < 1m));
        AssertSameValues(rounded.Concat(source));
        AssertSameValues(source.Union(rounded));
        AssertSameValues(source.Select(x => x > 0m ? Math.Round(x, 16) : x));
        AssertSameValues(source.Select(x => -Math.Abs(Math.Round(x, 16))));
        AssertSameValues(
            source.Select(x => Math.Max(Math.Round(x, 16), Math.Round(-x, 16)))
        );
        AssertSameValues(source.GroupBy(x => Math.Round(x, 16)).Select(g => g.Key));
        AssertSameValues(
            source.GroupBy(x => x > 0m).Select(g => g.Max(x => Math.Round(x, 16)))
        );
        AssertSameValues(
            source
                .GroupBy(x => x > 0m)
                .Select(g => g.OrderBy(x => x).Select(x => Math.Round(x, 16)).First())
        );
        AssertSameValues(
            source
                .GroupBy(x => x > 0m)
                .Select(g =>
                    g.OrderBy(x => x).Select(x => Math.Round(x, 16)).Distinct().Last()
                )
        );
        AssertSameValues(source.Select(x => rounded.Max()));
        AssertSameValues(
            Trees.Over(
                source,
                null,
                rows => rows.Order(),
                null,
                (x, w) => PostgreSqlWindows.Lag(w, r => Math.Round(r, 16), 1, 0m)
            )
        );
        AssertSameValues(
            Trees.WithRecursive(
                source,
                level => level.Where(x => x > 1e13m).Select(x => Math.Round(x / 9m, 16)),
                9
            )
        );
    }

    [Fact]
    public void ReadsAnArrayOfRoundedValues()
    {
        IQueryable<decimal[]> query = Trees.Over(
            Wide.AsQueryable().Where(x => x < 1e20m),
            null,
            rows => rows.Order(),
            PostgreSqlFrame.Rows(null, 0),
            (x, w) => w.Rows.Select(r => Math.Round(r, 16)).ToArray()
        );

        Assert.Equal(
            InMemoryOf(query).OrderBy(values => values.Length),
            Read(query).OrderBy(values => values.Length)
        );
    }

    [Fact]
    public void ReadsAProductOfValuesOfManyPlaces()
    {
        IQueryable<(int Key, decimal X, decimal Y)> source = Placed.AsQueryable();

        AssertSameValues(source.Select(r => r.X * r.Y));
        AssertSameValues(source.Select(r => (decimal?)(r.X * r.Y)));
        AssertSameValues(source.Select(r => 100m - (r.X * r.Y)));
        AssertSameValues(source.Where(r => r.X > 1m).Select(r => r.X * r.Y * r.X));
        AssertSameValues(source.Select(r => r.X * r.Y).Distinct().OrderBy(x => x));
        AssertSameValues(source.Select(r => r.X * r.Y).OrderBy(x => x).Distinct());
        AssertSameValues(source.OrderBy(r => r.X * r.Y).Select(r => r.X * r.Y).Take(2));
        AssertSameValues(source.Select(r => r.X * r.Y).Concat(source.Select(r => r.X)));
        AssertSameValues(source.GroupBy(r => r.X * r.Y).Select(g => g.Key));
        AssertSameValues(source.GroupBy(r => r.Key).Select(g => g.Max(r => r.X * r.Y)));
        AssertSameValues(source.GroupBy(r => r.Key).Select(g => g.Sum(r => r.X * r.Y)));
        AssertSameValues(source.Select(r => source.Min(p => p.X * p.Y)));
        AssertSameValues(
            Trees.Over(
                source,
                null,
                rows => rows.OrderBy(r => r.X),
                null,
                (r, w) => PostgreSqlWindows.FirstValue(w, p => p.X * p.Y)
            )
        );
    }

    // Every level of a recursion adds the places of the factor.
    [Fact]
    public void ReadsAValueMultipliedOnEveryLevelOfARecursion()
    {
        AssertSameValues(
            Trees.WithRecursive(
                new[] { 1000.000000001m, 3m }.AsQueryable(),
                level => level.Where(x => x > 0.001m).Select(x => x * 0.1m),
                20
            )
        );
        AssertSameValues(
            Trees.WithRecursive(
                new[] { 1000m, 3m }.AsQueryable().Select(x => x / 7m),
                level => level.Where(x => x < 1000m).Select(x => x + 500m),
                20
            )
        );
        AssertSameValues(
            Trees.WithRecursive(
                new[] { 1000m, 3m }.AsQueryable(),
                level =>
                    level
                        .Where(x => x < 1000m)
                        .Select(x => x < 10m ? x / 7m : x + 500m)
                        .Select(x => x + 11m),
                20
            )
        );
    }

    // A function of a window yields the quotient it reads, and a product of it has
    // more places than a decimal.
    [Fact]
    public void ReadsWhatIsComputedFromAQuotientOfAnotherRow()
    {
        AssertSameValues(
            Trees.Over(
                Placed.AsQueryable(),
                null,
                rows => rows.OrderBy(r => r.X),
                null,
                (r, w) => PostgreSqlWindows.Lag(w, p => p.X / p.Y, 1, 0m) * 1.7m
            )
        );
    }

    // decimal.Parse rounds a text of more digits than a decimal holds.
    [Fact]
    public void ReadsADecimalParsedFromMoreDigitsThanItHolds()
    {
        string[] texts =
        [
            "0.1234567890123456789012345678901234567890",
            "1.0000000000000000000000000000000000000000",
            "-98765432109876543210.98765432109876543210",
            "42",
        ];

        AssertSameValues(
            texts
                .AsQueryable()
                .Select(x => decimal.Parse(x, CultureInfo.InvariantCulture))
        );
    }

    // Rounded, a value keeps in the statement the places it is rounded to, which a
    // text of it is written with, and is compared and grouped as it is.
    [Fact]
    public void KeepsThePlacesOfARoundedValueInAText()
    {
        IQueryable<string> query = new[] { 100.00m, 2.505m, 7.25m }
            .AsQueryable()
            .Select(x => Math.Round(x, 2).ToString());

        Assert.Equal(["100.00", "2.50", "7.25"], InMemoryOf(query));
        Assert.Equal(["100.00", "2.50", "7.25"], Read(query));
    }

    private void AssertSameValues<T>(IQueryable<T> query)
    {
        Assert.Equal(InMemoryOf(query).Order(), Read(query).Order());
    }

    private static List<T> InMemoryOf<T>(IQueryable<T> query)
    {
        return [.. new EnumerableQuery<T>(InMemory.Rewrite(query.Expression))];
    }

    private List<T> Read<T>(IQueryable<T> query)
    {
        ResultSet result = database.Query(
            new PostgreSqlQuery(query.Expression).TextValue
        );
        return
        [
            .. result.Rows.Select(row =>
                (T)Materializer.Element(typeof(T), result, row)!
            ),
        ];
    }
}
