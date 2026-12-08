#pragma warning disable CS1718 // a value compared with itself is the subject

namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// Guid.NewGuid() is GEN_RANDOM_UUID(), a new value wherever it is written: the
// projection that creates one is a derived table for whatever reads it, so that a
// value read twice is the same value.
public sealed record VolatileProjectionTests
{
    [Fact]
    public void ReadsCreatedGuidTwiceFromDerivedTable()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Created = Guid.NewGuid() })
            .Select(x => new { x.Id, Same = x.Created == x.Created })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Id", t1."Created" = t1."Created" AS "Same" FROM (SELECT t0."Id", GEN_RANDOM_UUID() AS "Created" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsCreatedGuidOfTupleTwiceFromDerivedTable()
    {
        Expression query = Orders
            .Select(o => new ValueTuple<int, Guid>(o.Id, Guid.NewGuid()))
            .Select(x => new ValueTuple<int, bool>(x.Item1, x.Item2 == x.Item2))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."item1", t1."item2" = t1."item2" AS "item2" FROM (SELECT t0."Id" AS "item1", GEN_RANDOM_UUID() AS "item2" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByCreatedGuidOverDerivedTable()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Created = Guid.NewGuid() })
            .Where(x => x.Created != Guid.Empty)
            .Select(x => x.Created)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Created" FROM (SELECT t0."Id", GEN_RANDOM_UUID() AS "Created" FROM "Order" AS t0) AS t1 WHERE t1."Created" <> UUID '00000000-0000-0000-0000-000000000000'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersByCreatedGuidOverDerivedTable()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Created = Guid.NewGuid() })
            .OrderBy(x => x.Created)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Id", t1."Created" FROM (SELECT t0."Id", GEN_RANDOM_UUID() AS "Created" FROM "Order" AS t0) AS t1 ORDER BY t1."Created"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsCreatedScalarGuidTwiceFromDerivedTable()
    {
        Expression query = Orders
            .Select(o => Guid.NewGuid())
            .Select(g => g == g)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Value" = t1."Value" FROM (SELECT GEN_RANDOM_UUID() AS "Value" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsCreatedGuidOfNestedObjectFromDerivedTable()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Inner = new { Created = Guid.NewGuid() } })
            .Select(x => x.Inner.Created == x.Inner.Created)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t1."Inner.Created" = t1."Inner.Created" FROM (SELECT t0."Id", GEN_RANDOM_UUID() AS "Inner.Created" FROM "Order" AS t0) AS t1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CreatesGuidInPlaceWhenNothingReadsIt()
    {
        Expression query = Orders
            .Select(o => new { o.Id, Created = Guid.NewGuid() })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", GEN_RANDOM_UUID() AS "Created"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsProjectionWithoutCreatedValueInPlace()
    {
        Expression query = Orders
            .Select(o => new { o.Id, o.TrackingId })
            .Select(x => new { x.Id, Same = x.TrackingId == x.TrackingId })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t0."TrackingId" = t0."TrackingId" AS "Same"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
