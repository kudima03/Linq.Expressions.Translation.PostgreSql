using System.Globalization;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The values of a group, of a whole query and of a window's frame read in their order
// by a computed position, and counted: the shapes a median, a percentile and a mode
// are written with, compared with the same LINQ in memory.
[Collection(SharedDatabase.Name)]
public sealed class OrderedValueSemanticsTests(Database database)
{
    private static readonly int[] Total = [0];

    private static readonly PostgreSqlFrame Moving = PostgreSqlFrame.Rows(-3, 0);

    private static readonly PostgreSqlFrame Following = PostgreSqlFrame.Rows(1, 4);

    public static TheoryData<decimal> Fractions => [0m, 0.07m, 0.25m, 0.5m, 0.9m, 1m];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(1000)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void ReadsAnElementByAConstantPosition(int position)
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Up = g.Select(o => o.Discount)
                        .OrderBy(v => v)
                        .ElementAtOrDefault(position),
                    Down = g.Select(o => o.Discount)
                        .OrderDescending()
                        .ElementAtOrDefault(position),
                    Present = g.Select(o => o.Discount)
                        .Where(v => v != null)
                        .Order()
                        .ElementAtOrDefault(position),
                    Required = g.Select(o => o.Quantity)
                        .Order()
                        .ElementAtOrDefault(position),
                    Distinct = g.Select(o => o.Quantity)
                        .Distinct()
                        .Order()
                        .ElementAtOrDefault(position),
                    Weight = g.Select(o => o.Weight).Order().ElementAtOrDefault(position),
                    ByAnother = g.OrderByDescending(o => o.Id)
                        .Select(o => o.Note)
                        .ElementAtOrDefault(position),
                })
        );
    }

    // The continuous percentile: the values at the floor and the ceiling of the
    // position fraction * (n - 1), interpolated linearly between them.
    [Theory]
    [MemberData(nameof(Fractions))]
    public void InterpolatesBetweenTheNeighboursOfAPosition(decimal fraction)
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.Status)
                .Select(g => new
                {
                    g.Key,
                    Count = g.Count(o => o.Discount != null),
                    Lower = g.Select(o => o.Discount)
                        .Where(v => v != null)
                        .Order()
                        .ElementAtOrDefault(
                            (int)
                                Math.Floor(
                                    (g.Count(o => o.Discount != null) - 1) * fraction
                                )
                        ),
                    Upper = g.Select(o => o.Discount)
                        .Where(v => v != null)
                        .Order()
                        .ElementAtOrDefault(
                            (int)
                                Math.Ceiling(
                                    (g.Count(o => o.Discount != null) - 1) * fraction
                                )
                        ),
                    Weight = ((g.Count(o => o.Discount != null) - 1) * fraction)
                        - Math.Floor((g.Count(o => o.Discount != null) - 1) * fraction),
                })
                .Select(r => new
                {
                    r.Key,
                    r.Count,
                    Value = r.Lower + ((r.Upper - r.Lower) * r.Weight),
                })
        );
    }

    [Theory]
    [MemberData(nameof(Fractions))]
    public void InterpolatesDatesInDays(decimal fraction)
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.IsPaid)
                .Select(g => new
                {
                    g.Key,
                    Count = g.Count(),
                    Lower = g.Select(o => o.CreatedAt)
                        .Order()
                        .ElementAtOrDefault((int)Math.Floor((g.Count() - 1) * fraction)),
                    Upper = g.Select(o => o.CreatedAt)
                        .Order()
                        .ElementAtOrDefault(
                            (int)Math.Ceiling((g.Count() - 1) * fraction)
                        ),
                    Early = g.Select(o => DateOnly.FromDateTime(o.CreatedAt))
                        .Order()
                        .ElementAtOrDefault((int)Math.Floor((g.Count() - 1) * fraction)),
                    Late = g.Select(o => DateOnly.FromDateTime(o.CreatedAt))
                        .Order()
                        .ElementAtOrDefault(
                            (int)Math.Ceiling((g.Count() - 1) * fraction)
                        ),
                    Sooner = g.Select(o => o.DeliveryTime)
                        .Order()
                        .ElementAtOrDefault((int)Math.Floor((g.Count() - 1) * fraction)),
                    Later = g.Select(o => o.DeliveryTime)
                        .Order()
                        .ElementAtOrDefault(
                            (int)Math.Ceiling((g.Count() - 1) * fraction)
                        ),
                    Weight = ((g.Count() - 1) * fraction)
                        - Math.Floor((g.Count() - 1) * fraction),
                })
                .Select(r => new
                {
                    r.Key,
                    Moment = new DateTime(
                        10
                            * (long)
                                Math.Round(
                                    (
                                        r.Lower.Ticks
                                        + ((r.Upper.Ticks - r.Lower.Ticks) * r.Weight)
                                    ) * 0.1m,
                                    0,
                                    MidpointRounding.AwayFromZero
                                ),
                        DateTimeKind.Utc
                    ),
                    Day = DateOnly.FromDayNumber(
                        (int)
                            Math.Round(
                                r.Early.DayNumber
                                    + ((r.Late.DayNumber - r.Early.DayNumber) * r.Weight),
                                0,
                                MidpointRounding.AwayFromZero
                            )
                    ),
                    Time = new TimeOnly(
                        10
                            * (long)
                                Math.Round(
                                    (
                                        r.Sooner.Ticks
                                        + ((r.Later.Ticks - r.Sooner.Ticks) * r.Weight)
                                    ) * 0.1m,
                                    0,
                                    MidpointRounding.AwayFromZero
                                )
                    ),
                })
        );
    }

    // The discrete percentile, the value number ceiling(fraction * n): the exact
    // product, where PERCENTILE_DISC takes the fraction for a double precision and
    // 0.07 * 100 for more than 7.
    [Fact]
    public void ReadsTheExactPositionOfAFraction()
    {
        IQueryable<int> hundred = Enumerable.Range(1, 100).ToArray().AsQueryable();
        IQueryable<int> values = hundred
            .GroupBy(v => 1)
            .Select(g =>
                g.Order().ElementAtOrDefault((int)Math.Ceiling(g.Count() * 0.07m) - 1)
            );

        database.AssertSameRows(values);
        Assert.Equal(7, Assert.Single(database.Query(Text(values)).Rows)[0]);
        Assert.Equal(
            8,
            Assert.Single(
                database
                    .Query(
                        "SELECT PERCENTILE_DISC(0.07) WITHIN GROUP (ORDER BY v) FROM GENERATE_SERIES(1, 100) AS v"
                    )
                    .Rows
            )[0]
        );
    }

    // A result rounded once, half away from zero, to 28 significant digits: the digits
    // of its whole part tell the places left.
    [Theory]
    [InlineData("1", "2", "1.5")]
    [InlineData("0.0000000000000000000000000001", "0", "0.0000000000000000000000000001")]
    [InlineData(
        "1234567890123456789012345678",
        "1234567890123456789012345677",
        "1234567890123456789012345678"
    )]
    [InlineData(
        "-1234567890123456789012345678",
        "-1234567890123456789012345677",
        "-1234567890123456789012345678"
    )]
    [InlineData(
        "1.000000000000000000000000001",
        "1.000000000000000000000000002",
        "1.000000000000000000000000002"
    )]
    [InlineData("9.999999999999999999999999999", "10", "10")]
    [InlineData("0.9999999999999999999999999999", "1", "1")]
    [InlineData("-9999999999999999999999999999", "9999999999999999999999999999", "0")]
    public void RoundsAnInterpolatedValueOnce(string first, string second, string median)
    {
        IQueryable<decimal> values = new[]
        {
            Number(first),
            Number(second),
        }.AsQueryable();
        IQueryable<decimal> rounded = values
            .GroupBy(v => 1)
            .Select(g =>
                g.Order().ElementAtOrDefault(0)
                + (
                    (g.Order().ElementAtOrDefault(1) - g.Order().ElementAtOrDefault(0))
                    * 0.5m
                )
            )
            .Select(v =>
                Math.Round(
                    v,
                    29 - (Math.Truncate(Math.Abs(v)) * 10m).ToString().Length,
                    MidpointRounding.AwayFromZero
                )
            );

        object? value = Assert.Single(database.Query(Text(rounded)).Rows)[0];

        Assert.Equal(Number(median), value);
    }

    // The value that occurs most often, the least of several: the values grouped by
    // themselves, sorted by how many there are and then by their own order.
    [Fact]
    public void CountsTheOccurrencesOfAValue()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.IsPaid)
                .Select(g => new
                {
                    g.Key,
                    Quantity = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Priority = g.Select(o => o.Priority)
                        .Where(v => v != null)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Nullable = g.Select(o => o.Priority)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Gift = g.Select(o => o.IsGift)
                        .Where(v => v != null)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Shipped = g.Select(o => o.ShippedOn)
                        .Where(v => v != null)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.LongCount())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Time = g.Select(o => o.DeliveryTime)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Note = g.Select(o => o.Note)
                        .Where(v => v != null)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .ThenBy(q => q.Key, PostgreSqlCollation.C)
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Occurrences = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .Select(q => q.Count())
                        .FirstOrDefault(),
                    Values = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .Count(q => q.Count() > 1),
                })
        );
    }

    // Without an order of their own, the values that occur as often come by their
    // first occurrences in the order of the source.
    [Fact]
    public void BreaksTiesByTheFirstOccurrence()
    {
        database.AssertSameRows(
            Orders
                .OrderByDescending(o => o.Id)
                .GroupBy(o => o.IsPaid)
                .Select(g => new
                {
                    g.Key,
                    Mode = g.Select(o => o.Quantity)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                    Latest = g.OrderBy(o => o.CreatedAt)
                        .Select(o => o.Priority)
                        .GroupBy(v => v)
                        .OrderByDescending(q => q.Count())
                        .Select(q => q.Key)
                        .FirstOrDefault(),
                })
        );
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Tag = o
                    .Tags.GroupBy(t => t)
                    .OrderByDescending(q => q.Count())
                    .Select(q => q.Key)
                    .FirstOrDefault(),
            })
        );
    }

    // A whole query is one group by a constant, a subquery of its own that reads its
    // rows once, beside every row or in the one row of a total.
    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void ReadsTheValuesOfAWholeQuery(int least)
    {
        IQueryable<Order> rows = Orders.Where(o => o.Id > least);
        database.AssertSameRows(
            Total
                .AsQueryable()
                .Select(_ => new
                {
                    Median = rows.GroupBy(o => 1)
                        .Select(g =>
                            g.Select(o => o.Discount)
                                .Where(v => v != null)
                                .Order()
                                .ElementAtOrDefault(
                                    (g.Count(o => o.Discount != null) - 1) / 2
                                )
                        )
                        .FirstOrDefault(),
                    Mode = rows.GroupBy(o => 1)
                        .Select(g =>
                            g.Select(o => o.Note)
                                .Where(v => v != null)
                                .GroupBy(v => v)
                                .OrderByDescending(q => q.Count())
                                .ThenBy(q => q.Key, PostgreSqlCollation.C)
                                .Select(q => q.Key)
                                .FirstOrDefault()
                        )
                        .FirstOrDefault(),
                })
        );
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Distance = o.Total
                    - rows.GroupBy(x => 1)
                        .Select(g =>
                            (decimal?)
                                g.Select(x => x.Total)
                                    .Order()
                                    .ElementAtOrDefault((g.Count() - 1) / 2)
                        )
                        .FirstOrDefault(),
            })
        );
    }

    [Fact]
    public void FiltersAndSortsGroupsByTheirValues()
    {
        database.AssertSameSequence(
            Orders
                .GroupBy(o => o.CustomerId)
                .Where(g =>
                    g.Select(o => o.Total).Order().ElementAtOrDefault(g.Count() / 2) > 1m
                )
                .OrderBy(g =>
                    g.Select(o => o.Total).Order().ElementAtOrDefault(g.Count() / 2)
                )
                .ThenBy(g => g.Key)
                .Select(g => new { g.Key, Count = g.Count() })
        );
    }

    // One pass over the table: the values of every group are collected as its rows are
    // aggregated, and read as often as the statement asks for them.
    [Fact]
    public void ReadsTheTableOnce()
    {
        IQueryable<object> query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Lower = g.Select(o => o.Total).Order().ElementAtOrDefault(g.Count() / 2),
                Upper = g.Select(o => o.Total).Order().ElementAtOrDefault(g.Count() / 3),
                Mode = g.Select(o => o.Quantity)
                    .GroupBy(v => v)
                    .OrderByDescending(q => q.Count())
                    .ThenBy(q => q.Key)
                    .Select(q => q.Key)
                    .FirstOrDefault(),
            });

        string plan = string.Join(
            "\n",
            database.Query("EXPLAIN " + Text(query)).Rows.Select(row => row[0])
        );

        Assert.Equal(1, plan.Split(" on \"Order\" ").Length - 1);
    }

    [Fact]
    public void ReadsTheValuesOfAFrame()
    {
        foreach (PostgreSqlFrame frame in new[] { Moving, Following })
        {
            database.AssertSameRows(
                Trees.Over(
                    Orders,
                    o => o.IsPaid,
                    rows => rows.OrderBy(o => o.Id),
                    frame,
                    (o, w) =>
                        new
                        {
                            o.Id,
                            Median = w
                                .Rows.Select(x => x.Total)
                                .Order()
                                .ElementAtOrDefault(w.Rows.Count() / 2),
                            Down = w
                                .Rows.Select(x => x.Total)
                                .OrderDescending()
                                .Count(v => v > 1),
                            Up = w
                                .Rows.Select(x => x.Priority)
                                .OrderBy(v => v)
                                .ElementAtOrDefault(1),
                            Last = w
                                .Rows.Select(x => x.Priority)
                                .OrderByDescending(v => v)
                                .ElementAtOrDefault(1),
                            Present = w
                                .Rows.Select(x => x.Discount)
                                .Where(v => v != null)
                                .Order()
                                .ElementAtOrDefault(
                                    (w.Rows.Count(x => x.Discount != null) - 1) / 2
                                ),
                            Note = w
                                .Rows.Select(x => x.Note)
                                .Where(v => v != null)
                                .Order(StringComparer.Ordinal)
                                .ElementAtOrDefault(0),
                            Point = w
                                .Rows.Select(x => x.Note)
                                .OrderDescending(PostgreSqlCollation.C)
                                .ElementAtOrDefault(0),
                            Created = w
                                .Rows.Select(x => x.CreatedAt)
                                .OrderDescending()
                                .ElementAtOrDefault(1),
                        }
                )
            );
        }
    }

    // The rows of a frame as an array, whose elements a projection after the window
    // counts.
    [Fact]
    public void CountsTheOccurrencesOfAValueInAFrame()
    {
        foreach (PostgreSqlFrame frame in new[] { Moving, Following })
        {
            database.AssertSameRows(
                Trees
                    .Over(
                        Orders,
                        o => o.IsPaid,
                        rows => rows.OrderBy(o => o.Id),
                        frame,
                        (o, w) =>
                            new
                            {
                                o.Id,
                                Quantities = w.Rows.Select(x => x.Quantity).ToArray(),
                                Notes = w
                                    .Rows.Select(x => x.Note)
                                    .Where(v => v != null)
                                    .ToArray(),
                            }
                    )
                    .Select(r => new
                    {
                        r.Id,
                        r.Quantities,
                        Count = r.Notes.Length,
                        Joined = string.Join(", ", r.Notes),
                        Quantity = r
                            .Quantities.GroupBy(v => v)
                            .OrderByDescending(q => q.Count())
                            .ThenBy(q => q.Key)
                            .Select(q => q.Key)
                            .FirstOrDefault(),
                        Note = r
                            .Notes.GroupBy(v => v)
                            .OrderByDescending(q => q.Count())
                            .ThenBy(q => q.Key, PostgreSqlCollation.C)
                            .Select(q => q.Key)
                            .FirstOrDefault(),
                    })
            );
        }
    }

    private static string Text(IQueryable query)
    {
        return new PostgreSqlQuery(query.Expression).TextValue;
    }

    private static decimal Number(string text)
    {
        return decimal.Parse(text, CultureInfo.InvariantCulture);
    }
}
