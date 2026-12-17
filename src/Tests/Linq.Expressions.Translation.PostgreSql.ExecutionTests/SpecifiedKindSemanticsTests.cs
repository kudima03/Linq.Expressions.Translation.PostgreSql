namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// A DateTime column given the kind Utc, or read NULL where it is NULL and given the
// kind otherwise, is the column itself in the statement: it is compared, filtered
// and read in parts as the column, in the local zone of the session as in UTC.
[Collection(SharedDatabase.Name)]
public sealed class SpecifiedKindSemanticsTests(Database database)
{
    private static readonly DateTime Moment = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ComparesAColumnGivenTheKindUtc()
    {
        database.AssertSameRows(
            Readings
                .Where(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc) == Moment)
                .Select(r => r.Id)
        );
    }

    [Fact]
    public void ComparesAGuardedColumnGivenTheKindUtc()
    {
        database.AssertSameRows(
            Readings
                .Where(r =>
                    (
                        r.CheckedAt == null
                            ? null
                            : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                    ) == Moment
                )
                .Select(r => r.Id)
        );
    }

    [Fact]
    public void FiltersAGuardedColumnGivenTheKindUtcByARange()
    {
        database.AssertSameRows(
            Readings
                .Select(r => new
                {
                    r.Id,
                    At = r.CheckedAt == null
                        ? null
                        : (DateTime?)
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                })
                .Where(x => x.At >= Moment && x.At < Moment.AddDays(1))
                .Select(x => x.Id)
        );
    }

    [Fact]
    public void TestsAGuardedColumnGivenTheKindUtcForNull()
    {
        database.AssertSameRows(
            Readings
                .Select(r => new
                {
                    r.Id,
                    At = r.CheckedAt == null
                        ? null
                        : (DateTime?)
                            DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc),
                })
                .Where(x => x.At == null)
                .Select(x => x.Id)
        );
    }

    // Two nulls are equal, as the value is as nullable as the guarded one.
    [Fact]
    public void ComparesAGuardedColumnGivenTheKindUtcAsANullableValue()
    {
        database.AssertSameRows(
            Readings
                .Where(r =>
                    (
                        r.CheckedAt == null
                            ? null
                            : DateTime.SpecifyKind(r.CheckedAt.Value, DateTimeKind.Utc)
                    ) == r.CheckedAt
                )
                .Select(r => r.Id)
        );
    }

    [Fact]
    public void ReadsThePartsOfAColumnGivenTheKindUtc()
    {
        database.AssertSameRows(
            Readings
                .Select(r => DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc))
                .Select(x => new
                {
                    x.Year,
                    x.Day,
                    x.Hour,
                    x.Microsecond,
                })
        );
    }

    // The instant of a Utc DateTime is its UTC time, whatever the zone of the session.
    [Fact]
    public void ConvertsAColumnGivenTheKindUtcToTheInstantOfItsUtcTime()
    {
        database.AssertSameRows(
            Readings
                .Where(r => r.Id > 1)
                .Select(r => new
                {
                    r.Id,
                    At = (DateTimeOffset)
                        DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc),
                })
        );
    }

    [Fact]
    public void ComparesAColumnGivenTheKindUtcWithAnInstant()
    {
        DateTimeOffset instant = new(2024, 1, 1, 5, 0, 0, TimeSpan.FromHours(5));

        database.AssertSameRows(
            Readings
                .Where(r =>
                    (DateTimeOffset)DateTime.SpecifyKind(r.TakenAt, DateTimeKind.Utc)
                    >= instant
                )
                .Select(r => r.Id)
        );
    }
}
