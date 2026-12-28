namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

/// <summary>
/// A DateTime of no kind is a local time where it is converted to a DateTimeOffset, in
/// the time zone of the session, which stands for the local one: an instant.
/// </summary>
public sealed record LocalInstantTests
{
    [Fact]
    public void ConvertsALocalTimeToAnInstant()
    {
        Expression query = Orders.Select(o => (DateTimeOffset)o.CreatedAt).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(t0."CreatedAt" AS timestamptz)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The UTC time is read as the instant it stands for.
    [Fact]
    public void ReadsTheUtcTimeOfALocalTime()
    {
        Expression query = Orders
            .Select(o => ((DateTimeOffset)o.CreatedAt).UtcDateTime)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(t0."CreatedAt" AS timestamptz)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAPartOfTheUtcTimeOfALocalTime()
    {
        Expression query = Orders
            .Select(o => ((DateTimeOffset)o.CreatedAt).UtcDateTime.Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM (CAST(t0."CreatedAt" AS timestamptz) AT TIME ZONE 'UTC')) AS integer)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The offset is that of the local zone, so its parts are those of the local time.
    [Fact]
    public void ReadsAPartOfALocalTimeConvertedToAnInstant()
    {
        Expression query = Orders
            .Select(o => ((DateTimeOffset)o.CreatedAt).Date)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DATE_TRUNC('day', t0."CreatedAt")
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAPartOfAGroupKeyThatIsAnInstantOfALocalTime()
    {
        Expression query = Orders
            .GroupBy(o => (DateTimeOffset)o.CreatedAt)
            .Select(g => g.Key.Hour)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(HOUR FROM CAST(t0."CreatedAt" AS timestamptz)) AS integer)
                FROM "Order" AS t0
                GROUP BY CAST(t0."CreatedAt" AS timestamptz)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // An index on the timestamp serves the comparison.
    [Fact]
    public void ComparesALocalTimeWithAnInstantAsItIs()
    {
        Expression query = Orders
            .Where(o => o.CreatedAt < o.PaidAt)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE t0."CreatedAt" < t0."PaidAt"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FindsALocalTimeAmongInstants()
    {
        Expression query = Orders
            .Where(o =>
                new[] { DateTimeOffset.UnixEpoch }.Contains((DateTimeOffset)o.CreatedAt)
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE t0."CreatedAt" IN (TIMESTAMPTZ '1970-01-01 00:00:00+00')
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTwoLocalTimesAsInstants()
    {
        Expression query = Orders
            .Where(o =>
                (DateTimeOffset)o.CreatedAt == (DateTimeOffset)o.CreatedAt.AddHours(1)
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CAST(t0."CreatedAt" AS timestamptz) = CAST(t0."CreatedAt" + (1 * INTERVAL '1 hour') AS timestamptz)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
