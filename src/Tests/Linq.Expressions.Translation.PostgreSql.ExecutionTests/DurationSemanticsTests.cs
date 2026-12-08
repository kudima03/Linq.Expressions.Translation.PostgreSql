namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// A duration divided by a duration is the quotient of their ticks, a total the ticks
// divided as a double, the division .NET makes, and a duration of any count of ticks
// is built exactly: a product of an interval and a number is exact to 2^53
// microseconds only. The fraction of a total shows its last digits, which the
// comparison of the whole number rounds away.
[Collection(SharedDatabase.Name)]
public sealed class DurationSemanticsTests(Database database)
{
    private static readonly DateTime Origin = new(2000, 1, 1);

    private static readonly DateTime Last = new(9999, 12, 31, 23, 59, 59);

    [Fact]
    public void DividesADurationByADuration()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Hours = (o.CreatedAt - Origin) / TimeSpan.FromHours(1),
                    Weeks = (o.CreatedAt - Origin) / TimeSpan.FromDays(7),
                    Computed = (o.CreatedAt - Origin)
                        / TimeSpan.FromTicks((o.Quantity + 1) * 10_000_000L),
                })
        );
    }

    [Fact]
    public void TakesTheTotalsOfALongDuration()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Minutes = (Last.AddSeconds(-o.Quantity) - Origin).TotalMinutes
                        - Math.Floor(
                            (Last.AddSeconds(-o.Quantity) - Origin).TotalMinutes
                        ),
                    Hours = (Last.AddSeconds(-o.Quantity) - Origin).TotalHours
                        - Math.Floor((Last.AddSeconds(-o.Quantity) - Origin).TotalHours),
                    Days = (Last.AddSeconds(-o.Quantity) - Origin).TotalDays
                        - Math.Floor((Last.AddSeconds(-o.Quantity) - Origin).TotalDays),
                    Seconds = (Last.AddSeconds(-o.Quantity) - Origin).TotalSeconds,
                    Milliseconds = (o.CreatedAt - Origin).TotalMilliseconds,
                })
        );
    }

    [Fact]
    public void BuildsDurationsFromTheLargestTickCounts()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Largest = TimeSpan.FromTicks(
                        ((long.MaxValue / 10) - o.Quantity) * 10
                    ),
                    Smallest = TimeSpan.FromTicks(
                        ((long.MinValue / 10) + o.Quantity) * 10
                    ),
                    Small = TimeSpan.FromTicks(o.Points * 10),
                })
        );
    }

    [Fact]
    public void AddsTheLargestTickCountsToADate()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Moved = o.CreatedAt.AddTicks(o.Points * 10_000_000),
                    Far = Origin.AddTicks(2_524_556_159_999_999_990 - (o.Quantity * 10)),
                })
        );
    }
}
