namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A duration divided by a duration is the quotient of their ticks, as PostgreSQL
// divides no interval by an interval, and a total divides the ticks as double
// precision numbers, the division .NET makes.
public sealed record DurationArithmeticTests
{
    [Fact]
    public void DividesDurationByConstantDuration()
    {
        DateTime origin = new(2000, 1, 1);

        Expression query = Orders
            .Select(o => (o.CreatedAt - origin) / TimeSpan.FromHours(1))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(EPOCH FROM (t0."CreatedAt" - TIMESTAMP '2000-01-01 00:00:00')) * 10000000 AS double precision) / CAST(EXTRACT(EPOCH FROM INTERVAL 'PT1H') * 10000000 AS double precision) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DividesDurationByComputedDuration()
    {
        DateTime origin = new(2000, 1, 1);

        Expression query = Orders
            .Select(o => (o.CreatedAt - origin) / TimeSpan.FromTicks(o.Points))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(EPOCH FROM (t0."CreatedAt" - TIMESTAMP '2000-01-01 00:00:00')) * 10000000 AS double precision) / CAST(EXTRACT(EPOCH FROM (((t0."Points" / 36000000000) * INTERVAL '1 hour') + (((t0."Points" % 36000000000) / 10) * INTERVAL '1 microsecond'))) * 10000000 AS double precision) FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DividesDurationByNumber()
    {
        DateTime origin = new(2000, 1, 1);

        Expression query = Orders.Select(o => (o.CreatedAt - origin) / 2.0).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."CreatedAt" - TIMESTAMP '2000-01-01 00:00:00') / 2
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTotalMinutesAsQuotientOfTicks()
    {
        DateTime origin = new(2000, 1, 1);

        Expression query = Orders
            .Select(o => (o.CreatedAt - origin).TotalMinutes)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(EPOCH FROM (t0."CreatedAt" - TIMESTAMP '2000-01-01 00:00:00')) * 10000000 AS double precision) / 600000000 FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AddsTicksOfAnyCountToDateTime()
    {
        Expression query = Orders.Select(o => o.CreatedAt.AddTicks(o.Points)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CreatedAt" + (((t0."Points" / 36000000000) * INTERVAL '1 hour') + (((t0."Points" % 36000000000) / 10) * INTERVAL '1 microsecond'))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
