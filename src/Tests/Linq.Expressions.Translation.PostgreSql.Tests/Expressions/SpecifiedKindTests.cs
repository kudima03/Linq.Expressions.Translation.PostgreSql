namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// DateTime.SpecifyKind keeps the ticks and gives the kind: the value is the timestamp
// it is, so a column given the kind Utc is still the column, compared and read in
// parts as it is, and read at the UTC offset where it leaves the statement.
public sealed record SpecifiedKindTests
{
    private static readonly DateTime Moment = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ReadsAColumnGivenTheKindUtcAtTheUtcOffset()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAColumnGivenACapturedKind()
    {
        DateTimeKind kind = DateTimeKind.Utc;
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, kind))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesAColumnGivenTheKindUtcAsTheColumn()
    {
        Expression query = Readings
            .Where(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc) == Moment)
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE t0."TakenAt" = TIMESTAMP '2024-01-01 00:00:00'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersAColumnGivenTheKindUtcByARange()
    {
        Expression query = Readings
            .Where(r =>
                DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc) >= Moment
                && DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc) < Moment.AddDays(1)
            )
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE (t0."TakenAt" >= TIMESTAMP '2024-01-01 00:00:00') AND (t0."TakenAt" < TIMESTAMP '2024-01-02 00:00:00')
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsThePartsOfAColumnGivenTheKindUtcFromTheColumn()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc).Year)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(EXTRACT(YEAR FROM t0."TakenAt") AS integer)
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ConvertsAColumnGivenTheKindUtcToTheInstantOfItsUtcTime()
    {
        Expression query = Readings
            .Select(r =>
                (DateTimeOffset)DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesAColumnGivenTheKindUtcWithUtcNow()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc))
            .Concat(Readings.Select(r => DateTime.UtcNow))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt" AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                UNION ALL
                SELECT NOW()
                FROM "Reading" AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GivesTheKindUtcToBothKindsOfAConditional()
    {
        Expression query = Readings
            .Select(r =>
                DateTime.SpecifyKind(r.Id > 1 ? Moment : r.TakenAt, DateTimeKind.Utc)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" > 1 THEN TIMESTAMP '2024-01-01 00:00:00' ELSE t0."TakenAt" END AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsTheKindUtcOfAValueGivenItAgain()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT NOW()
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAUtcValueGivenTheKindUnspecifiedAsItsTimestamp()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT NOW() AT TIME ZONE 'UTC'
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesAValueGivenTheKindUnspecifiedWithAColumn()
    {
        Expression query = Readings
            .Select(r =>
                DateTime.SpecifyKind(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                    DateTimeKind.Unspecified
                )
            )
            .Concat(Readings.Select(r => r.TakenAt))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt"
                FROM "Reading" AS t0
                UNION ALL
                SELECT t1."TakenAt"
                FROM "Reading" AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAColumnGivenTheKindUnspecifiedAsTheColumn()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Unspecified))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt"
                FROM "Reading" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsTheKindLocal()
    {
        Expression query = Readings
            .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Local))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains(
            "DateTimeKind.Local",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsAKindThatIsNotAConstant()
    {
        Expression query = Readings
            .Select(r =>
                DateTime.SpecifyKind(
                    r.TakenAt,
                    r.Id > 1 ? DateTimeKind.Utc : DateTimeKind.Unspecified
                )
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );

        Assert.Contains("constant kind", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ComparesAComputedUtcValueGivenTheKindUnspecifiedAsItIs()
    {
        Expression query = Readings
            .Where(r =>
                DateTime.SpecifyKind(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc).AddDays(1),
                    DateTimeKind.Unspecified
                ) > Moment
            )
            .Select(r => r.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Reading" AS t0
                WHERE (t0."TakenAt" + (1 * INTERVAL '1 day')) > TIMESTAMP '2024-01-01 00:00:00'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void GivesTheKindUnspecifiedToAnAggregateOfUtcValues()
    {
        Expression query = Readings
            .GroupBy(r => r.Id % 2)
            .Select(g => new
            {
                g.Key,
                Latest = DateTime.SpecifyKind(
                    g.Max(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc)),
                    DateTimeKind.Unspecified
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id" % 2 AS "Key", MAX(t0."TakenAt") AS "Latest"
                FROM "Reading" AS t0
                GROUP BY t0."Id" % 2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersAUtcColumnGivenTheKindUnspecifiedAsTheColumn()
    {
        Expression query = Readings
            .Select(r =>
                DateTime.SpecifyKind(
                    DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                    DateTimeKind.Unspecified
                )
            )
            .Where(x => x.Year > 2000)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."TakenAt"
                FROM "Reading" AS t0
                WHERE CAST(EXTRACT(YEAR FROM t0."TakenAt") AS integer) > 2000
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
