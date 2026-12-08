namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// The parts of a DateTimeOffset are those of the time at its offset. A timestamptz
// keeps none: an instant computed from a constant is read at the offset of the
// constant, and a column, whose offset is unknown, in the time zone of the session.
public sealed record OffsetPartTests
{
    [Fact]
    public void ReadsHourOfComputedInstantAtOffsetOfConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => shifted.AddHours(o.Quantity).Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM ((TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour')) AT TIME ZONE INTERVAL '+05:00')) AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsPartsOfComputedInstantAtNegativeOffset()
    {
        DateTimeOffset western = new(2024, 2, 29, 23, 30, 0, new TimeSpan(-5, -30, 0));

        Expression query = Orders
            .Select(o => new
            {
                western.AddDays(o.Quantity).Day,
                western.AddMinutes(o.Quantity).Minute,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(DAY FROM ((TIMESTAMPTZ '2024-02-29 23:30:00-05:30' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 day')) AT TIME ZONE INTERVAL '-05:30')) AS integer) AS "Day", CAST(EXTRACT(MINUTE FROM ((TIMESTAMPTZ '2024-02-29 23:30:00-05:30' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 minute')) AT TIME ZONE INTERVAL '-05:30')) AS integer) AS "Minute" FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsDateOfComputedInstantAtOffsetOfConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => shifted.AddHours(o.Quantity).Date)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DATE_TRUNC('day', (TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour')) AT TIME ZONE INTERVAL '+05:00')
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsTimeOfDayOfComputedInstantAtOffsetOfConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => shifted.AddHours(o.Quantity).TimeOfDay)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT ((TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour')) AT TIME ZONE INTERVAL '+05:00') - DATE_TRUNC('day', (TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour')) AT TIME ZONE INTERVAL '+05:00')
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsDayOfWeekOfInstantAddedToConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => (shifted + TimeSpan.FromTicks(o.Points)).DayOfWeek)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(DOW FROM ((TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (((t0."Points" / 36000000000) * INTERVAL '1 hour') + (((t0."Points" % 36000000000) / 10) * INTERVAL '1 microsecond'))) AT TIME ZONE INTERVAL '+05:00')) AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsMillisecondOfInstantSubtractedFromConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => (shifted - TimeSpan.FromTicks(o.Points)).Millisecond)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(TRUNC(EXTRACT(MILLISECONDS FROM ((TIMESTAMPTZ '2024-02-29 23:30:00+05:00' - (((t0."Points" / 36000000000) * INTERVAL '1 hour') + (((t0."Points" % 36000000000) / 10) * INTERVAL '1 microsecond'))) AT TIME ZONE INTERVAL '+05:00'))) AS integer) % 1000 FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsHourOfCurrentUtcInstantAtUtc()
    {
        Expression query = Orders
            .Select(o => DateTimeOffset.UtcNow.AddHours(o.Quantity).Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM ((NOW() + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour')) AT TIME ZONE INTERVAL '+00:00')) AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsHourOfCurrentUtcInstant()
    {
        Expression query = Orders.Select(o => DateTimeOffset.UtcNow.Hour).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM (NOW() AT TIME ZONE INTERVAL '+00:00')) AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsHourOfColumnInSessionTimeZone()
    {
        Expression query = Orders.Select(o => o.PaidAt!.Value.Hour).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM t0."PaidAt") AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsHourOfCurrentLocalInstantInSessionTimeZone()
    {
        Expression query = Orders
            .Select(o => DateTimeOffset.Now.AddHours(o.Quantity).Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM (NOW() + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour'))) AS integer) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByHourOfProjectedCurrentUtcInstant()
    {
        Expression query = Orders
            .Select(o => new { o.Id, At = DateTimeOffset.UtcNow })
            .Where(x => x.At.Hour > 12)
            .Select(x => x.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CAST(EXTRACT(HOUR FROM (NOW() AT TIME ZONE INTERVAL '+00:00')) AS integer) > 12
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The column of a derived table keeps the offset of the value it names.
    [Fact]
    public void ReadsHourOfComputedInstantOfDerivedTableAtOffsetOfConstant()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => shifted.AddHours(o.Quantity))
            .Distinct()
            .Select(moment => moment.Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM (t1."Value" AT TIME ZONE INTERVAL '+05:00')) AS integer)
                FROM (
                    SELECT DISTINCT TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour') AS "Value"
                    FROM "Order" AS t0
                ) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The rows of a set operation come from both sides, each with offsets of its own.
    [Fact]
    public void ReadsHourOfUnitedInstantsInSessionTimeZone()
    {
        DateTimeOffset shifted = new(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(5));

        Expression query = Orders
            .Select(o => shifted.AddHours(o.Quantity))
            .Union(Orders.Select(o => o.PaidAt!.Value))
            .Select(moment => moment.Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM t2."Value") AS integer)
                FROM (
                    SELECT TIMESTAMPTZ '2024-02-29 23:30:00+05:00' + (CAST(t0."Quantity" AS double precision) * INTERVAL '1 hour') AS "Value"
                    FROM "Order" AS t0
                    UNION
                    SELECT t1."PaidAt"
                    FROM "Order" AS t1
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
