using System.Globalization;
using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The clocks of a named zone: the local time of an instant, and the instant of a local
// time, also where a change of the clocks skips or repeats it. The expected values of
// the theories are those of the IANA database; the zone of the session is
// America/New_York and has no part in them.
[Collection(SharedDatabase.Name)]
public sealed class TimeZoneSemanticsTests(Database database)
{
    private const string OutOfRange = "timestamp out of range";

    // Zones whose clocks change by an hour, by half an hour, at midnight, by a whole
    // day, without daylight saving, or never.
    private static readonly string[] Zones =
    [
        "Africa/Cairo",
        "Africa/Casablanca",
        "America/New_York",
        "America/Port-au-Prince",
        "America/St_Johns",
        "Asia/Beirut",
        "Asia/Kathmandu",
        "Asia/Pyongyang",
        "Atlantic/Azores",
        "Australia/Lord_Howe",
        "Etc/GMT-3",
        "Europe/Dublin",
        "Europe/Moscow",
        "Pacific/Apia",
        "UTC",
    ];

    // Times around each change of the clocks of the zones from 2008 to 2016, from 90
    // minutes before the time it skips or repeats to two hours and a half after it.
    private static IEnumerable<(DateTime At, string Zone)> Changes()
    {
        foreach (string zone in Zones)
        {
            TimeZoneInfo clocks = TimeZoneInfo.FindSystemTimeZoneById(zone);
            DateTime hour = new(2008, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (; hour.Year < 2017; hour = hour.AddHours(1))
            {
                TimeSpan before = clocks.GetUtcOffset(hour);
                TimeSpan after = clocks.GetUtcOffset(hour.AddHours(1));
                if (before == after)
                {
                    continue;
                }
                TimeSpan least = before < after ? before : after;
                TimeSpan span = (before - after).Duration() + TimeSpan.FromHours(4);
                TimeSpan step = TimeSpan.FromTicks(span.Ticks / 16);
                for (int index = 0; index <= 16; index++)
                {
                    yield return (
                        DateTime.SpecifyKind(
                            hour + least - TimeSpan.FromMinutes(90) + (index * step),
                            DateTimeKind.Unspecified
                        ),
                        zone
                    );
                }
            }
        }
    }

    private static IQueryable<(DateTime At, string Zone)> Times { get; } =
        Changes().ToArray().AsQueryable();

    // The first instant of a computed key, read for each element of its group.
    // Observed: ERROR: aggregate function calls cannot be nested.
    [Fact]
    public void ReadsTheFirstInstantOfAGroupKeyForItsElements()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CreatedAt.Date)
                .Select(g => new
                {
                    g.Key,
                    Start = g.Max(o =>
                        PostgreSqlTimeZone.FirstInstant(g.Key, "Europe/Paris")
                    ),
                    Paid = g.Count(o =>
                        PostgreSqlTimeZone.FirstInstant(g.Key, "Europe/Paris") < o.PaidAt
                    ),
                    Later = g.Where(o =>
                            PostgreSqlTimeZone.FirstInstant(g.Key, "Europe/Paris")
                            < o.PaidAt
                        )
                        .Sum(o => o.Quantity),
                    First = g.OrderBy(o =>
                            PostgreSqlTimeZone.FirstInstant(g.Key, "Europe/Paris")
                        )
                        .ThenBy(o => o.Id)
                        .Select(o => o.Id)
                        .First(),
                })
        );
    }

    [Fact]
    public void ReadsTheClocksAroundTheirChanges()
    {
        database.AssertSameRows(
            Times.Select(t => new
            {
                t.At,
                t.Zone,
                Local = PostgreSqlTimeZone.LocalTime(
                    DateTime.SpecifyKind(t.At, DateTimeKind.Utc),
                    t.Zone
                ),
            })
        );
    }

    [Fact]
    public void FindsTheInstantsOfLocalTimesAroundTheChangesOfTheClocks()
    {
        database.AssertSameRows(
            Times.Select(t => new
            {
                t.At,
                t.Zone,
                Instant = PostgreSqlTimeZone.Instant(t.At, t.Zone),
            })
        );
    }

    [Fact]
    public void FindsTheFirstInstantsOfLocalTimesAroundTheChangesOfTheClocks()
    {
        database.AssertSameRows(
            Times.Select(t => new
            {
                t.At,
                t.Zone,
                Instant = PostgreSqlTimeZone.FirstInstant(t.At, t.Zone),
            })
        );
    }

    [Theory]
    [InlineData("2024-03-31T22:30:00", "Europe/Moscow", "2024-04-01T01:30:00")]
    [InlineData("2024-03-31T22:30:00", "America/New_York", "2024-03-31T18:30:00")]
    [InlineData("2024-03-31T22:30:00", "Asia/Kathmandu", "2024-04-01T04:15:00")]
    [InlineData("2024-03-31T22:30:00", "UTC", "2024-03-31T22:30:00")]
    [InlineData("2024-03-31T22:30:00", "GMT", "2024-03-31T22:30:00")]
    // Fixed offsets, whose sign POSIX reverses.
    [InlineData("2024-03-31T22:30:00", "Etc/GMT-3", "2024-04-01T01:30:00")]
    [InlineData("2024-03-31T22:30:00", "Etc/GMT+12", "2024-03-31T10:30:00")]
    [InlineData("2024-03-31T22:30:00", "Etc/GMT-14", "2024-04-01T12:30:00")]
    // Offsets of seconds.
    [InlineData("1900-01-01T00:00:00", "Europe/Amsterdam", "1900-01-01T00:19:32")]
    [InlineData("1900-01-01T00:00:00", "Europe/Moscow", "1900-01-01T02:30:17")]
    [InlineData("1840-01-01T00:00:00", "Pacific/Guam", "1839-12-31T09:39:00")]
    // The ends of the years 0001 to 9999.
    [InlineData("0001-01-01T00:00:00.000001", "Asia/Tokyo", "0001-01-01T09:18:59.000001")]
    [InlineData("0001-01-01T04:56:02", "America/New_York", "0001-01-01T00:00:00")]
    [InlineData("9999-12-31T14:59:59.999999", "Asia/Tokyo", "9999-12-31T23:59:59.999999")]
    public void ReadsTheClocksOfAZone(string instant, string zone, string local)
    {
        DateTime at = Moment(instant);

        AssertMoment(
            local,
            Moments(at, zone)
                .Select(t =>
                    PostgreSqlTimeZone.LocalTime(
                        DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                        t.Item2
                    )
                )
        );
        AssertMoment(
            local,
            Moments(at, zone)
                .Select(t =>
                    PostgreSqlTimeZone.LocalTime(
                        DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                        zone
                    )
                )
        );
    }

    [Theory]
    // Once.
    [InlineData(
        "2024-01-31T18:30:00",
        "America/New_York",
        "2024-01-31T23:30:00",
        "2024-01-31T23:30:00"
    )]
    // Twice.
    [InlineData(
        "2024-11-03T01:30:00",
        "America/New_York",
        "2024-11-03T06:30:00",
        "2024-11-03T05:30:00"
    )]
    // The clocks go from 01:59:59.999999 back to 01:00, which they then show again.
    [InlineData(
        "2024-11-03T01:00:00",
        "America/New_York",
        "2024-11-03T06:00:00",
        "2024-11-03T05:00:00"
    )]
    [InlineData(
        "2024-11-03T02:00:00",
        "America/New_York",
        "2024-11-03T07:00:00",
        "2024-11-03T07:00:00"
    )]
    // Never: at the start of the gap, within it, at its end.
    [InlineData(
        "2024-03-10T02:00:00",
        "America/New_York",
        "2024-03-10T07:00:00",
        "2024-03-10T07:00:00"
    )]
    [InlineData(
        "2024-03-10T02:30:00.000001",
        "America/New_York",
        "2024-03-10T07:30:00.000001",
        "2024-03-10T07:00:00"
    )]
    [InlineData(
        "2024-03-10T03:00:00",
        "America/New_York",
        "2024-03-10T07:00:00",
        "2024-03-10T07:00:00"
    )]
    // A midnight and a whole day that do not exist.
    [InlineData(
        "2024-04-26T00:00:00",
        "Africa/Cairo",
        "2024-04-25T22:00:00",
        "2024-04-25T22:00:00"
    )]
    [InlineData(
        "2011-12-30T12:00:00",
        "Pacific/Apia",
        "2011-12-30T22:00:00",
        "2011-12-30T10:00:00"
    )]
    // Offsets of seconds: the 28 seconds Amsterdam skipped in 1937, when it left its
    // local mean time, and a day shown twice, Alaska's in 1867.
    [InlineData(
        "1937-07-01T00:00:10",
        "Europe/Amsterdam",
        "1937-06-30T22:40:38",
        "1937-06-30T22:40:28"
    )]
    [InlineData(
        "1867-10-19T12:00:00",
        "America/Juneau",
        "1867-10-19T20:57:41",
        "1867-10-18T20:57:41"
    )]
    [InlineData(
        "1900-01-01T00:19:32",
        "Europe/Amsterdam",
        "1900-01-01T00:00:00",
        "1900-01-01T00:00:00"
    )]
    // The ends of the years 0001 to 9999.
    [InlineData(
        "0001-01-01T09:18:59.000001",
        "Asia/Tokyo",
        "0001-01-01T00:00:00.000001",
        "0001-01-01T00:00:00.000001"
    )]
    [InlineData(
        "9999-12-31T18:59:59.999999",
        "America/New_York",
        "9999-12-31T23:59:59.999999",
        "9999-12-31T23:59:59.999999"
    )]
    public void FindsTheInstantsOfALocalTime(
        string local,
        string zone,
        string instant,
        string first
    )
    {
        IQueryable<(DateTime, string)> times = Moments(Moment(local), zone);

        AssertMoment(
            instant,
            times.Select(t => PostgreSqlTimeZone.Instant(t.Item1, t.Item2).UtcDateTime)
        );
        AssertMoment(
            first,
            times.Select(t =>
                PostgreSqlTimeZone.FirstInstant(t.Item1, t.Item2).UtcDateTime
            )
        );
        AssertMoment(
            first,
            times.Select(t => PostgreSqlTimeZone.FirstInstant(t.Item1, zone).UtcDateTime)
        );
    }

    [Theory]
    [InlineData("Europe/Atlantis")]
    [InlineData("Europe/Moscow ")]
    [InlineData("Europe/Moscow\n")]
    // An abbreviation, an offset and POSIX rules, all of which PostgreSQL reads.
    [InlineData("MSK")]
    [InlineData("EST")]
    [InlineData("+03:00")]
    [InlineData("-3")]
    [InlineData("3")]
    [InlineData("UTC+3")]
    [InlineData("Europe/Atlantis3")]
    [InlineData("Etc/GMT-15")]
    [InlineData("<A/B>-3")]
    [InlineData("posixrules")]
    [InlineData("")]
    public void FailsForATextThatNamesNoZone(string zone)
    {
        DateTime at = new(2024, 1, 1);
        IQueryable<(DateTime, string)> times = Moments(at, zone);

        AssertFails(
            times.Select(t =>
                PostgreSqlTimeZone.LocalTime(
                    DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                    t.Item2
                )
            ),
            "not recognized"
        );
        AssertFails(
            times.Select(t => PostgreSqlTimeZone.Instant(t.Item1, t.Item2)),
            "not recognized"
        );
        AssertFails(
            times.Select(t => PostgreSqlTimeZone.FirstInstant(t.Item1, t.Item2)),
            "not recognized"
        );
        AssertFails(
            times.Select(t => PostgreSqlTimeZone.Instant(t.Item1, zone)),
            "not recognized"
        );
    }

    // PostgreSQL finds a zone whatever the letter case of its name.
    [Fact]
    public void FindsAZoneInAnotherLetterCase()
    {
        AssertMoment(
            "2024-01-01T03:00:00",
            Moments(new DateTime(2024, 1, 1), "EUROPE/MOSCOW")
                .Select(t =>
                    PostgreSqlTimeZone.LocalTime(
                        DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                        t.Item2
                    )
                )
        );
    }

    // A constant that names no zone fails when a row reaches it, not before.
    [Fact]
    public void LeavesAConstantThatNamesNoZoneToTheRowsThatReachIt()
    {
        AssertMoment(
            "2024-01-01T00:00:00",
            Moments(new DateTime(2024, 1, 1), "UTC")
                .Select(t =>
                    t.Item2 == "UTC"
                        ? t.Item1
                        : PostgreSqlTimeZone.LocalTime(
                            new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
                            "UTC+3"
                        )
                )
        );
    }

    [Fact]
    public void FailsForALocalTimeOutsideTheYearsOfADateTime()
    {
        AssertFails(
            Moments(new DateTime(1, 1, 1, 0, 0, 0, 0, 1), "America/New_York")
                .Select(t =>
                    PostgreSqlTimeZone
                        .LocalTime(
                            DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                            t.Item2
                        )
                        .Hour
                ),
            OutOfRange
        );
        AssertFails(
            Moments(new DateTime(9999, 12, 31, 15, 0, 0), "Asia/Tokyo")
                .Select(t =>
                    PostgreSqlTimeZone
                        .LocalTime(
                            DateTime.SpecifyKind(t.Item1, DateTimeKind.Utc),
                            t.Item2
                        )
                        .Hour
                ),
            OutOfRange
        );
    }

    [Fact]
    public void FailsForAnInstantOutsideTheYearsOfADateTime()
    {
        foreach (
            IQueryable<(DateTime, string)> times in new[]
            {
                Moments(new DateTime(1, 1, 1, 9, 18, 58), "Asia/Tokyo"),
                Moments(new DateTime(9999, 12, 31, 19, 0, 0), "America/New_York"),
            }
        )
        {
            AssertFails(
                times.Select(t =>
                    PostgreSqlTimeZone.Instant(t.Item1, t.Item2).UtcDateTime.Hour
                ),
                OutOfRange
            );
            AssertFails(
                times.Select(t =>
                    PostgreSqlTimeZone.FirstInstant(t.Item1, t.Item2).UtcDateTime.Hour
                ),
                OutOfRange
            );
        }
    }

    [Fact]
    public void ReadsANullZoneOrTimeAsNull()
    {
        IQueryable<(DateTime?, string?)> times = new (DateTime?, string?)[]
        {
            (new DateTime(2024, 3, 10, 2, 30, 0), null),
            (null, "America/New_York"),
            (null, null),
        }.AsQueryable();

        ResultSet result = database.Query(
            new PostgreSqlQuery(
                times
                    .Select(t => new
                    {
                        Local = (DateTime?)
                            PostgreSqlTimeZone.LocalTime(
                                DateTime.SpecifyKind(t.Item1!.Value, DateTimeKind.Utc),
                                t.Item2!
                            ),
                        Instant = (DateTimeOffset?)
                            PostgreSqlTimeZone.Instant(t.Item1!.Value, t.Item2!),
                        First = (DateTimeOffset?)
                            PostgreSqlTimeZone.FirstInstant(t.Item1!.Value, t.Item2!),
                        Constant = (DateTimeOffset?)
                            PostgreSqlTimeZone.FirstInstant(t.Item1!.Value, null!),
                    })
                    .Expression
            ).TextValue
        );

        Assert.Equal(3, result.Rows.Count);
        Assert.All(result.Rows, row => Assert.All(row, Assert.Null));
    }

    // The start of a local day, a month later in the local calendar and the local day
    // itself, each a value of the ones before it.
    [Fact]
    public void ComposesLocalTimesAndInstants()
    {
        database.AssertSameRows(
            Times.Select(t => new
            {
                t.At,
                t.Zone,
                Day = DateOnly.FromDateTime(
                    PostgreSqlTimeZone.LocalTime(
                        DateTime.SpecifyKind(t.At, DateTimeKind.Utc),
                        t.Zone
                    )
                ),
                Start = PostgreSqlTimeZone
                    .FirstInstant(
                        PostgreSqlTimeZone
                            .LocalTime(
                                DateTime.SpecifyKind(t.At, DateTimeKind.Utc),
                                t.Zone
                            )
                            .Date,
                        t.Zone
                    )
                    .UtcDateTime,
                Later = PostgreSqlTimeZone
                    .FirstInstant(
                        PostgreSqlTimeZone
                            .LocalTime(
                                DateTime.SpecifyKind(t.At, DateTimeKind.Utc),
                                t.Zone
                            )
                            .AddMonths(1),
                        t.Zone
                    )
                    .UtcDateTime,
            })
        );
    }

    // A group by a local day: the key, its start read from the key, and the start of
    // the day of an aggregate.
    [Fact]
    public void ReadsTheKeyAndTheAggregatesOfAGroup()
    {
        database.AssertSameRows(
            Times
                .GroupBy(t => new
                {
                    t.Zone,
                    Day = PostgreSqlTimeZone
                        .LocalTime(DateTime.SpecifyKind(t.At, DateTimeKind.Utc), t.Zone)
                        .Date,
                })
                .Where(g =>
                    PostgreSqlTimeZone.FirstInstant(g.Key.Day, g.Key.Zone)
                    > new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero)
                )
                .Select(g => new
                {
                    g.Key.Zone,
                    g.Key.Day,
                    Start = PostgreSqlTimeZone.FirstInstant(g.Key.Day, g.Key.Zone),
                    First = PostgreSqlTimeZone.FirstInstant(g.Min(t => t.At), g.Key.Zone),
                    Count = g.Count(),
                })
        );
    }

    [Fact]
    public void GroupsByTheStartOfALocalDay()
    {
        database.AssertSameRows(
            Times
                .GroupBy(t =>
                    PostgreSqlTimeZone.FirstInstant(t.At.Date, t.Zone).UtcDateTime
                )
                .Select(g => new
                {
                    g.Key,
                    g.Key.Year,
                    Count = g.Count(),
                })
        );
    }

    // The value of a window function is read from a derived table.
    [Fact]
    public void ReadsTheValueOfAWindowFunction()
    {
        database.AssertSameSequence(
            Trees
                .Over(
                    Orders,
                    null,
                    rows => rows.OrderBy(r => r.Id),
                    null,
                    (r, w) => new { r.Id, Latest = w.Rows.Max(x => x.CreatedAt.Date) }
                )
                .Where(r => r.Id > 0)
                .OrderBy(r =>
                    PostgreSqlTimeZone.FirstInstant(r.Latest.AddYears(-1), "UTC")
                )
                .ThenBy(r => r.Id)
                .Select(r => new
                {
                    r.Id,
                    Instant = PostgreSqlTimeZone.FirstInstant(
                        r.Latest,
                        "America/New_York"
                    ),
                })
        );
    }

    // An aggregate over all rows, beside each of them.
    [Fact]
    public void ReadsAnAggregateOfEveryRow()
    {
        database.AssertSameRows(
            Orders.Select(o => new
            {
                o.Id,
                Start = PostgreSqlTimeZone.FirstInstant(
                    Orders.Max(x => x.CreatedAt).Date,
                    "Europe/Moscow"
                ),
            })
        );
    }

    private static DateTime Moment(string text)
    {
        return DateTime.Parse(text, CultureInfo.InvariantCulture);
    }

    private static IQueryable<(DateTime, string)> Moments(DateTime at, string zone)
    {
        // Two rows: PostgreSQL computes neither while it plans the statement.
        return new[] { (at, zone), (at, zone) }.AsQueryable();
    }

    private void AssertMoment(string expected, IQueryable<DateTime> query)
    {
        ResultSet result = database.Query(
            new PostgreSqlQuery(query.Expression).TextValue
        );
        Assert.Equal(2, result.Rows.Count);
        Assert.All(result.Rows, row => Assert.Equal(Moment(expected), row[0]));
    }

    private void AssertFails<T>(IQueryable<T> query, string message)
    {
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(new PostgreSqlQuery(query.Expression).TextValue)
        );
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }
}
