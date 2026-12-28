namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The parts of a DateTimeOffset are those of the time at its offset, which a
// timestamptz does not keep: an instant computed from a constant is read at the
// offset of the constant, not in the time zone of the session (America/New_York).
[Collection(SharedDatabase.Name)]
public sealed class OffsetPartSemanticsTests(Database database)
{
    private static readonly DateTimeOffset Shifted = new(
        2024,
        2,
        29,
        23,
        30,
        0,
        TimeSpan.FromHours(5)
    );

    private static readonly DateTimeOffset Western = new(
        2024,
        12,
        31,
        23,
        45,
        30,
        new TimeSpan(-9, -30, 0)
    );

    [Fact]
    public void TakesThePartsOfADateTimeOffsetAtItsOffset()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Shifted.AddHours(o.Quantity).Hour,
                    Shifted.AddHours(o.Quantity).Day,
                    Shifted.AddHours(o.Quantity).Month,
                    Shifted.AddHours(o.Quantity).DayOfWeek,
                    Shifted.AddHours(o.Quantity).DayOfYear,
                    Shifted.AddHours(o.Quantity).Date,
                    Shifted.AddHours(o.Quantity).TimeOfDay,
                })
        );
    }

    [Fact]
    public void TakesThePartsOfADateTimeOffsetAtANegativeOffset()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Western.AddMinutes(o.Quantity * 10).Year,
                    Western.AddMinutes(o.Quantity * 10).Hour,
                    Western.AddMinutes(o.Quantity * 10).Minute,
                    Added = (Western + TimeSpan.FromTicks(o.Points * 10)).Second,
                    Subtracted = (Western - TimeSpan.FromTicks(o.Points * 10)).Hour,
                })
        );
    }

    [Fact]
    public void FiltersByAPartOfADateTimeOffsetAtItsOffset()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => Shifted.AddHours(o.Quantity).Day == 1)
                .OrderBy(o => o.Id)
                .Select(o => o.Id)
        );
    }

    [Fact]
    public void TakesThePartsOfADateTimeOffsetOfADerivedTableAtItsOffset()
    {
        database.AssertSameRows(
            Orders
                .Select(o => Shifted.AddHours(o.Quantity))
                .Distinct()
                .Select(moment => new { moment.Day, moment.Hour })
        );
    }

    // An instant of no known offset is read in the time zone of the session: its date
    // is a midnight without a zone, and its time of day the one its clocks show, also
    // on the day they change (2024-03-10 in America/New_York).
    // Observed: DATE_TRUNC('day', timestamptz) is an instant, read as 05:00 UTC, and
    // 08:15:30 less it is 07:15:30.
    [Fact]
    public void TakesTheDateAndTheTimeOfDayOfAnInstantInTheZoneOfTheSession()
    {
        database.AssertSameRows(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => (DateTimeOffset)o.CreatedAt)
                .Take(100)
                .Select(moment => new
                {
                    moment.Date,
                    moment.TimeOfDay,
                    moment.Hour,
                    Midnight = moment.Date == new DateTime(2024, 3, 10),
                })
        );
        database.AssertSameRows(
            Orders
                .GroupBy(o => (DateTimeOffset)o.CreatedAt)
                .Select(g => new { g.Key.Date, g.Key.TimeOfDay })
        );
    }

    // The offset a column was written with is lost, so its rows are not those of LINQ to
    // Objects: 2024-06-30 22:30 UTC is 18:30 in America/New_York.
    [Fact]
    public void TakesTheDateOfAColumnInTheZoneOfTheSession()
    {
        IQueryable<DateTime> query = Orders
            .Where(o => o.Id == 7)
            .Select(o => o.PaidAt!.Value.Date);

        object? date = Assert.Single(
            Assert.Single(
                database.Query(new PostgreSqlQuery(query.Expression).TextValue).Rows
            )
        );
        DateTime midnight = Assert.IsType<DateTime>(date);
        Assert.Equal(new DateTime(2024, 6, 30), midnight);
        Assert.Equal(DateTimeKind.Unspecified, midnight.Kind);
    }
}
