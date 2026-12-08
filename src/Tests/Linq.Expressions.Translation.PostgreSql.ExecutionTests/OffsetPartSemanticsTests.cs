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
}
