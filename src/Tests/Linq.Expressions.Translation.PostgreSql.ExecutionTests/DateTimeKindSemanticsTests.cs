#pragma warning disable CA1861 // the constant arrays are the sources under test

using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The kind of a DateTime read back from SQL: a value LINQ to Objects gives the kind
// Utc reads back as Utc, and a value of another kind does not take the kind Utc from
// a value it is mixed with: a column that would be of the kind Utc on some rows and
// Unspecified on others is refused, as a PostgreSQL column is a timestamp or a
// timestamptz. Canonical compares timestamps without their kind, so each row is
// compared as its canonical text and the kind of the DateTime it holds.
[Collection(SharedDatabase.Name)]
public sealed class DateTimeKindSemanticsTests(Database database)
{
    // #129: a Utc constant read back as a result is a TIMESTAMP literal, a timestamp,
    // read with the kind Unspecified.
    [Fact]
    public void ReadsUtcConstantWithItsKind()
    {
        AssertSameKinds(
            Orders.Select(o => new
            {
                o.Id,
                Moment = new DateTime(2005, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            }),
            row => row.Moment
        );
    }

    // #129: VALUES (TIMESTAMP '2000-01-01 00:00:00') for an element of the kind Utc.
    [Fact]
    public void ReadsUtcInMemoryValuesWithTheirKind()
    {
        AssertSameKinds(
            new[]
            {
                new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            }.AsQueryable(),
            moment => moment
        );
    }

    // #129: a CASE of a Utc and an unspecified DateTime is of one kind on some rows
    // and of the other on the rest, which no column can be read as.
    [Fact]
    public void RefusesConditionalBranchesOfTwoKinds()
    {
        AssertRefused(
            Orders.Select(o => new
            {
                o.Id,
                Moment = o.Id % 2 == 0
                    ? new DateTime(2005, 1, 1, o.Quantity, 0, 0, DateTimeKind.Utc)
                    : new DateTime(2005, 1, 1, o.Quantity, 0, 0),
            })
        );
    }

    // #129: the default of FirstOrDefault, default(DateTime), is Unspecified where
    // the values of the group are Utc.
    [Fact]
    public void RefusesUtcValuesWithAnUnspecifiedDefault()
    {
        AssertRefused(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    First = g.Where(o => o.Quantity > 5)
                        .Select(o => new DateTime(
                            2024,
                            1,
                            1,
                            o.Quantity,
                            0,
                            0,
                            DateTimeKind.Utc
                        ))
                        .FirstOrDefault(),
                })
        );
    }

    // #129: Max returns the Utc value for the orders before 2005 and the unspecified
    // one for the others.
    [Fact]
    public void RefusesMaximumOfTwoKinds()
    {
        AssertRefused(
            Orders.Select(o => new
            {
                o.Id,
                Latest = new[]
                {
                    new DateTime(2000 + o.Id, 1, 1),
                    new DateTime(2005, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                }.Max(),
            })
        );
    }

    // #129: Min returns the unspecified value for the orders from 2005 and the Utc
    // one for the others.
    [Fact]
    public void RefusesMinimumOfTwoKinds()
    {
        AssertRefused(
            Orders.Select(o => new
            {
                o.Id,
                Earliest = new[]
                {
                    new DateTime(2000 + o.Id, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    new DateTime(2005, 1, 1),
                }.Min(),
            })
        );
    }

    // A column given the kind Utc is read at the UTC offset, a timestamptz, which
    // the client reads with the kind Utc, at the bounds of a DateTime too.
    [Fact]
    public void ReadsAColumnGivenTheKindUtcWithItsKind()
    {
        AssertSameKinds(
            Readings.Select(r => new
            {
                r.Id,
                At = DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
            }),
            row => row.At
        );
    }

    [Fact]
    public void ReadsAGuardedColumnGivenTheKindUtcWithItsKind()
    {
        AssertSameKinds(
            Readings.Select(r => new
            {
                r.Id,
                At = r.CheckedAt == null
                    ? null
                    : (DateTime?)
                        DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
            }),
            row => row.At ?? default
        );
    }

    [Fact]
    public void GroupsByAGuardedColumnGivenTheKindUtcWithItsKind()
    {
        AssertSameKinds(
            Readings
                .GroupBy(r =>
                    r.CheckedAt == null
                        ? null
                        : (DateTime?)
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                )
                .Select(g => new { g.Key, Count = g.Count() }),
            row => row.Key ?? default
        );
    }

    [Fact]
    public void JoinsOnAGuardedColumnGivenTheKindUtcWithItsKind()
    {
        AssertSameKinds(
            Readings.Join(
                Readings,
                r =>
                    r.CheckedAt == null
                        ? null
                        : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                s => (DateTime?)DateTime.SpecifyKind(s.TakenAt, DateTimeKind.Utc),
                (r, s) =>
                    new
                    {
                        r.Id,
                        Other = s.Id,
                        At = DateTime.SpecifyKind(s.TakenAt, DateTimeKind.Utc),
                    }
            ),
            row => row.At
        );
    }

    [Fact]
    public void ReadsTheExtremesOfAColumnGivenTheKindUtcWithTheirKind()
    {
        AssertSameKinds(
            Readings
                .GroupBy(r => r.Id % 2)
                .Select(g => new
                {
                    g.Key,
                    Latest = g.Max(r =>
                        DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc)
                    ),
                    Earliest = g.Min(r =>
                        DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc)
                    ),
                }),
            row => row.Earliest
        );
    }

    [Fact]
    public void ReadsAUtcColumnGivenTheKindUnspecifiedWithoutAKind()
    {
        AssertSameKinds(
            Readings.Select(r => new
            {
                r.Id,
                At = DateTime.SpecifyKind(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                    DateTimeKind.Unspecified
                ),
            }),
            row => row.At
        );
    }

    private static void AssertRefused<T>(IQueryable<T> query)
    {
        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query.Expression).TextValue
        );
        Assert.Contains("Utc on some rows", exception.Message, StringComparison.Ordinal);
    }

    // The rows of both sides in any order, each with the kind of its DateTime.
    private void AssertSameKinds<T>(IQueryable<T> query, Func<T, DateTime> moment)
    {
        List<string> expected =
        [
            .. new EnumerableQuery<T>(InMemory.Rewrite(query.Expression))
                .AsEnumerable()
                .Select(row => Describe(row, moment)),
        ];
        Assert.True(expected.Count > 0, "The query must return rows to compare.");
        ResultSet result = database.Query(
            new PostgreSqlQuery(query.Expression).TextValue
        );
        List<string> actual =
        [
            .. result.Rows.Select(row =>
                Describe((T)Materializer.Element(typeof(T), result, row)!, moment)
            ),
        ];
        expected.Sort(StringComparer.Ordinal);
        actual.Sort(StringComparer.Ordinal);
        if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
        {
            string line = Environment.NewLine + "  ";
            throw new XunitException(
                $"LINQ to Objects and PostgreSQL disagree.{Environment.NewLine}"
                    + $"SQL: {result.Sql}{Environment.NewLine}"
                    + $"LINQ to Objects:{line}{string.Join(line, expected)}"
                    + $"{Environment.NewLine}PostgreSQL:{line}{string.Join(line, actual)}"
            );
        }
    }

    private static string Describe<T>(T row, Func<T, DateTime> moment)
    {
        return $"{Canonical.Describe(row)} {moment(row).Kind}";
    }

    // A DateTime of no kind is a local time to .NET, and one of the session's zone to
    // PostgreSQL: converted to a DateTimeOffset it is an instant, whose UTC time was
    // read as the timestamp itself, five hours off in America/New_York.
    [Fact]
    public void ReadsTheUtcTimeOfALocalTimeAsAnInstant()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                ((DateTimeOffset)o.CreatedAt).UtcDateTime,
                UtcHour = ((DateTimeOffset)o.CreatedAt).UtcDateTime.Hour,
                Summer = ((DateTimeOffset)o.CreatedAt.AddMonths(6)).UtcDateTime,
                ((DateTimeOffset)o.CreatedAt).Hour,
                ((DateTimeOffset)o.CreatedAt).Date,
                ((DateTimeOffset)o.CreatedAt).TimeOfDay,
            })
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => (DateTimeOffset)o.CreatedAt)
                .Select(g => new
                {
                    g.Key,
                    g.Key.UtcDateTime,
                    g.Key.Hour,
                    Count = g.Count(),
                })
        );
        database.AssertSameRows(
            Readings
                .Where(r => r.CheckedAt == null || r.CheckedAt.Value.Year == 2024)
                .Select(r => new
                {
                    r.Id,
                    At = r.CheckedAt == null
                        ? (DateTime?)null
                        : ((DateTimeOffset?)r.CheckedAt).Value.UtcDateTime,
                })
        );
    }

    // The column of the result is a timestamptz, which a client reads as an instant.
    [Fact]
    public void ReadsALocalTimeConvertedToAnInstantAsOne()
    {
        IQueryable<DateTimeOffset> query = Orders.Select(o =>
            (DateTimeOffset)o.CreatedAt
        );

        database.AssertSameRows(query);
        Assert.All(
            database.Query(new PostgreSqlQuery(query.Expression).TextValue).Rows,
            row => Assert.Equal(DateTimeKind.Utc, Assert.IsType<DateTime>(row[0]).Kind)
        );
    }

    // Two local times are apart, or equal, as their instants are: across the change to
    // daylight saving time, 02:30 is skipped and is the instant of 03:30.
    [Fact]
    public void ComputesWithTheInstantsOfTwoLocalTimes()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Elapsed = (DateTimeOffset)new DateTime(2024, 3, 10, 12, o.Quantity, 0)
                    - (DateTimeOffset)new DateTime(2024, 3, 9, 12, o.Quantity, 0),
                Skipped = (DateTimeOffset)new DateTime(2024, 3, 10, 2, o.Quantity, 0)
                    == (DateTimeOffset)new DateTime(2024, 3, 10, 3, o.Quantity, 0),
                Before = (DateTimeOffset)new DateTime(2024, 3, 10, 3, o.Quantity, 0)
                    <= (DateTimeOffset)new DateTime(2024, 3, 10, 2, o.Quantity, 0),
                Later = o.PaidAt > o.CreatedAt,
                Same = o.PaidAt == o.CreatedAt,
                Read = o.PaidAt ?? o.CreatedAt,
            })
        );
    }

    // PostgreSQL finds a key of GROUP BY as a whole only, not the timestamp in it.
    [Fact]
    public void ComparesAGroupKeyThatIsAnInstantOfALocalTime()
    {
        DateTimeOffset[] moments =
        [
            new(2024, 1, 15, 15, 30, 0, TimeSpan.Zero),
            DateTimeOffset.UnixEpoch,
        ];
        database.AssertSameRows(
            Orders
                .GroupBy(o => (DateTimeOffset)o.CreatedAt)
                .Where(g => g.Key > DateTimeOffset.UnixEpoch)
                .Select(g => new
                {
                    g.Key,
                    Same = g.Key == moments[0],
                    Listed = moments.Contains(g.Key),
                    Paid = g.Count(o => o.PaidAt == g.Key),
                })
        );
    }
}
