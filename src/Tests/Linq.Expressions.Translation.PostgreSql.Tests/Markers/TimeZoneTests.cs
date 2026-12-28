namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// PostgreSqlTimeZone: AT TIME ZONE of a zone that a value names. Every result is moved
// to the ends of PostgreSQL's range and back, which fails for one outside the years
// 0001 to 9999.
public sealed record TimeZoneTests
{
    private const string Held =
        "+ INTERVAL '2491921032 hours') - INTERVAL '2533235256 hours') + INTERVAL '41314224 hours'";

    private const string Names =
        "'^(?!(UTC|GMT|Etc/GMT([+-]?0|[+]([1-9]|1[0-2])|-([1-9]|1[0-4]))|[A-Z][A-Za-z_]+(/[A-Z][A-Za-z_-]*){1,2})$)'";

    private const string Nameless = "'-not an IANA time zone: '";

    // The subquery that finds the first instant of a local time in a zone.
    private static string First(string local, string zone)
    {
        return $"""
            (((
            SELECT CASE WHEN v.e AT TIME ZONE v.z = v.l THEN v.e
            WHEN v.u AT TIME ZONE v.z = v.l OR (v.u - INTERVAL '1 microsecond') AT TIME ZONE v.z < v.l THEN v.u
            ELSE (
                SELECT MIN(s)
                FROM (
                    SELECT MIN(m) AS m
                    FROM GENERATE_SERIES(DATE_TRUNC('second', v.u) - INTERVAL '24 hours', DATE_TRUNC('second', v.u), INTERVAL '5 minutes') AS m
                    WHERE m AT TIME ZONE v.z > v.l
                ) AS c, GENERATE_SERIES(c.m - INTERVAL '5 minutes', c.m, INTERVAL '1 second') AS s
                WHERE s AT TIME ZONE v.z > v.l
            ) END
            FROM (
                SELECT v.l, v.z, v.u, (v.l - ((v.u - INTERVAL '24 hours') AT TIME ZONE v.z - (v.u - INTERVAL '24 hours') AT TIME ZONE 'UTC')) AT TIME ZONE 'UTC' AS e
                FROM (
                    SELECT v.l, v.z, v.l AT TIME ZONE v.z AS u
                    FROM (
                        SELECT {local} AS l, {zone} AS z
                        OFFSET 0
                    ) AS v
                ) AS v
            ) AS v
            ) {Held}
            """;
    }

    [Fact]
    public void ReadsTheLocalTimeOfAnInstant()
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.LocalTime(o.PaidAt!.Value, "Europe/Moscow"))
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."PaidAt" AT TIME ZONE 'Europe/Moscow') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void ReadsTheLocalTimeOfADateTimeOfTheKindUtc()
    {
        string zone = "Etc/GMT-3";
        Expression query = Readings
            .Select(r =>
                DateOnly.FromDateTime(
                    PostgreSqlTimeZone.LocalTime(
                        DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                        zone
                    )
                )
            )
            .Expression;

        AssertSql(
            $"""
            SELECT CAST(((((t0."TakenAt" AT TIME ZONE 'UTC') AT TIME ZONE 'Etc/GMT-3') {Held} AS date)
            FROM "Reading" AS t0
            """,
            query
        );
    }

    // A DateTime of no kind converts through the time zone of the session.
    [Fact]
    public void ReadsTheLocalTimeOfADateTimeOfNoKind()
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.LocalTime(o.CreatedAt, "UTC"))
            .Expression;

        AssertSql(
            $"""
            SELECT (((CAST(t0."CreatedAt" AS timestamptz) AT TIME ZONE 'UTC') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void ReadsTheInstantOfALocalTime()
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.Instant(o.CreatedAt, "Europe/Moscow"))
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."CreatedAt" AT TIME ZONE 'Europe/Moscow') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void ReadsTheFirstInstantOfALocalTime()
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.FirstInstant(o.CreatedAt, "Europe/Moscow"))
            .Expression;

        AssertSql(
            $"""
            SELECT {First("t0.\"CreatedAt\"", "'Europe/Moscow'")}
            FROM "Order" AS t0
            """,
            query
        );
    }

    // A text of the row that names no zone is made one that PostgreSQL does not read
    // as an offset or an abbreviation.
    [Fact]
    public void ChecksTheNameOfAZoneOfTheRow()
    {
        string zone = $"REGEXP_REPLACE(t0.\"Note\", {Names}, {Nameless})";
        Expression query = Orders
            .Select(o => new
            {
                Local = (DateTime?)PostgreSqlTimeZone.LocalTime(o.PaidAt!.Value, o.Note!),
                First = (DateTimeOffset?)
                    PostgreSqlTimeZone.FirstInstant(o.CreatedAt, o.Note!),
            })
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."PaidAt" AT TIME ZONE {zone}) {Held} AS "Local", {First(
                "t0.\"CreatedAt\"",
                zone
            )} AS "First"
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Theory]
    [InlineData("UTC")]
    [InlineData("GMT")]
    [InlineData("Europe/Berlin")]
    [InlineData("America/Argentina/Buenos_Aires")]
    [InlineData("America/Port-au-Prince")]
    [InlineData("Etc/UTC")]
    [InlineData("Etc/GMT")]
    [InlineData("Etc/GMT0")]
    [InlineData("Etc/GMT+12")]
    [InlineData("Etc/GMT-14")]
    public void WritesAConstantNameAsItIs(string zone)
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.Instant(o.CreatedAt, zone))
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."CreatedAt" AT TIME ZONE '{zone}') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    // It fails when a row reaches it: the subquery keeps the planner from folding it.
    [Theory]
    [InlineData("")]
    [InlineData("MSK")]
    [InlineData("utc")]
    [InlineData("UTC+3")]
    [InlineData("Etc/GMT+13")]
    [InlineData("Etc/GMT-15")]
    [InlineData("Europe/Atlantis3")]
    [InlineData("posix/Europe/Berlin")]
    public void LeavesAConstantThatIsNoNameToFail(string zone)
    {
        Expression query = Orders
            .Select(o => PostgreSqlTimeZone.Instant(o.CreatedAt, zone))
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."CreatedAt" AT TIME ZONE (SELECT '-not an IANA time zone: {zone}')) {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void TypesANullZone()
    {
        Expression query = Orders
            .Select(o => (DateTimeOffset?)PostgreSqlTimeZone.Instant(o.CreatedAt, null!))
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."CreatedAt" AT TIME ZONE CAST(NULL AS text)) {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    // The instant is a DateTimeOffset, whose UtcDateTime is a DateTime of the kind Utc,
    // read as the instant.
    [Fact]
    public void ReadsTheUtcTimeOfAnInstantAsTheInstant()
    {
        Expression query = Orders
            .Select(o =>
                PostgreSqlTimeZone.Instant(o.CreatedAt, "Europe/Moscow").UtcDateTime
            )
            .Expression;

        AssertSql(
            $"""
            SELECT (((t0."CreatedAt" AT TIME ZONE 'Europe/Moscow') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void ReadsTheLocalTimeOfTheUtcTimeOfAnInstant()
    {
        Expression query = Orders
            .Select(o =>
                PostgreSqlTimeZone.LocalTime(
                    PostgreSqlTimeZone.FirstInstant(o.CreatedAt, "UTC").UtcDateTime,
                    "Europe/Moscow"
                )
            )
            .Expression;

        AssertSql(
            $"""
            SELECT (((({First(
                "t0.\"CreatedAt\"",
                "'UTC'"
            )}) AT TIME ZONE 'Europe/Moscow') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void RefusesALocalTimeOfTheKindUtc()
    {
        Expression instant = Readings
            .Select(r =>
                PostgreSqlTimeZone.Instant(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                    "UTC"
                )
            )
            .Expression;
        Expression first = Readings
            .Select(r =>
                PostgreSqlTimeZone.FirstInstant(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                    "UTC"
                )
            )
            .Expression;

        AssertRefused("kind Utc", instant);
        AssertRefused("kind Utc", first);
    }

    // PostgreSQL finds a computed key of GROUP BY in a subquery only in an aggregate.
    [Fact]
    public void ReadsAComputedKeyOfAGroupInASubquery()
    {
        Expression query = Orders
            .GroupBy(o => o.CreatedAt.Date)
            .Select(g => new
            {
                g.Key,
                First = PostgreSqlTimeZone.FirstInstant(g.Key, "Europe/Moscow"),
            })
            .Expression;

        AssertSql(
            $"""
            SELECT DATE_TRUNC('day', t0."CreatedAt") AS "Key", {First(
                "MIN(DATE_TRUNC('day', t0.\"CreatedAt\"))",
                "'Europe/Moscow'"
            )} AS "First"
            FROM "Order" AS t0
            GROUP BY DATE_TRUNC('day', t0."CreatedAt")
            """,
            query
        );
    }

    [Fact]
    public void ReadsAnAggregateAndAColumnKeyOfAGroupInASubquery()
    {
        Expression query = Orders
            .GroupBy(o => o.Number)
            .Select(g => PostgreSqlTimeZone.FirstInstant(g.Max(o => o.CreatedAt), g.Key))
            .Expression;

        AssertSql(
            $"""
            SELECT {First(
                "MAX(t0.\"CreatedAt\")",
                $"REGEXP_REPLACE(t0.\"Number\", {Names}, {Nameless})"
            )}
            FROM "Order" AS t0
            GROUP BY t0."Number"
            """,
            query
        );
    }

    [Fact]
    public void RefusesWhatASubqueryCannotReadOfAGroup()
    {
        Expression count = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                PostgreSqlTimeZone.FirstInstant(new DateTime(2024, 1, g.Count()), "UTC")
            )
            .Expression;
        Expression mixed = Orders
            .GroupBy(o => o.CreatedAt.Date)
            .Select(g =>
                PostgreSqlTimeZone.FirstInstant(g.Key.AddDays(g.Max(o => o.Id)), "UTC")
            )
            .Expression;

        AssertRefused("COUNT(*)", count);
        AssertRefused("COUNT(*)", mixed);
    }

    [Fact]
    public void RefusesAWindowFunctionOfItsOwnSelector()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                null,
                null,
                (o, w) =>
                    PostgreSqlTimeZone.FirstInstant(w.Rows.Max(x => x.CreatedAt), "UTC")
            )
            .Expression;

        AssertRefused("window function", query);
    }

    [Fact]
    public void ReadsAWindowFunctionOfADerivedTable()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                null,
                null,
                (o, w) => new { o.Id, Latest = w.Rows.Max(x => x.CreatedAt) }
            )
            .Select(r => PostgreSqlTimeZone.FirstInstant(r.Latest, "UTC"))
            .Expression;

        AssertSql(
            $"""
            SELECT {First("t1.\"Latest\"", "'UTC'")}
            FROM (
                SELECT t0."Id", MAX(t0."CreatedAt") OVER () AS "Latest"
                FROM "Order" AS t0
            ) AS t1
            """,
            query
        );
    }

    // AT TIME ZONE itself reads a window function where it is.
    [Fact]
    public void ReadsTheLocalTimeOfAWindowFunction()
    {
        Expression query = Trees
            .Over(
                Orders,
                null,
                null,
                null,
                (o, w) => PostgreSqlTimeZone.Instant(w.Rows.Max(x => x.CreatedAt), "UTC")
            )
            .Expression;

        AssertSql(
            $"""
            SELECT (((MAX(t0."CreatedAt") OVER () AT TIME ZONE 'UTC') {Held}
            FROM "Order" AS t0
            """,
            query
        );
    }

    [Fact]
    public void ReadsAnAggregateOfEveryRowAsASubquery()
    {
        Expression query = Orders
            .Select(o =>
                PostgreSqlTimeZone.FirstInstant(Orders.Max(x => x.CreatedAt), "UTC")
            )
            .Expression;

        AssertSql(
            $"""
            SELECT {First(
                "(SELECT MAX(t1.\"CreatedAt\") FROM \"Order\" AS t1)",
                "'UTC'"
            )}
            FROM "Order" AS t0
            """,
            query
        );
    }

    private static void AssertSql(string expected, Expression query)
    {
        Assert.Equal(Sql.Valid(expected), new PostgreSqlQuery(query).TextValue);
    }

    private static void AssertRefused(string reason, Expression query)
    {
        NotSupportedException refused = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
    }
}
