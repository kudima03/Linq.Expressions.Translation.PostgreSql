namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// The seed of a recursion is one SELECT with named columns. A one-element in-memory
// seed, a SELECT without FROM until its element is read, is its VALUES row; a seed
// whose element has no columns, a window, the rows of its frame or the group of a
// GroupJoin, is rejected as it is where it is projected.
public sealed record RecursionSeedShapeTests
{
    [Fact]
    public void ReadsAOneElementSeedAsItsRow()
    {
        int[] one = [1];

        Expression query = Trees
            .WithRecursive(
                one.AsQueryable(),
                level => level.Where(x => x < 5).Select(x => x + 1)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t3."Value"
                FROM (
                    WITH RECURSIVE t1 AS (
                        SELECT t0."Value"
                        FROM (
                            VALUES (1)
                        ) AS t0 ("Value")
                        UNION ALL
                        SELECT t2."Value" + 1 AS "Value"
                        FROM t1 AS t2
                        WHERE t2."Value" < 5
                    )
                    SELECT t1."Value"
                    FROM t1
                ) AS t3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAOneTupleSeedAsItsRow()
    {
        Expression query = Trees
            .WithRecursive(
                new[] { (1, "a") }.AsQueryable(),
                level =>
                    level
                        .Where(x => x.Item1 < 3)
                        .Select(x => new ValueTuple<int, string>(
                            x.Item1 + 1,
                            x.Item2 + "b"
                        ))
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t3."Item1", t3."Item2"
                FROM (
                    WITH RECURSIVE t1 AS (
                        SELECT t0."Item1", t0."Item2"
                        FROM (
                            VALUES (1, CAST('a' AS text))
                        ) AS t0 ("Item1", "Item2")
                        UNION ALL
                        SELECT t2."Item1" + 1 AS "Item1", t2."Item2" || 'b' AS "Item2"
                        FROM t1 AS t2
                        WHERE t2."Item1" < 3
                    )
                    SELECT t1."Item1", t1."Item2"
                    FROM t1
                ) AS t3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LimitsTheDepthOfAOneElementSeed()
    {
        long[] one = [1L];

        Expression query = Trees
            .WithRecursive(
                one.AsQueryable(),
                level => level.Where(x => x < 5).Select(x => x + 1),
                10
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t3."Value"
                FROM (
                    WITH RECURSIVE t1 AS (
                        SELECT t0."Value", CAST(0 AS bigint) AS "$depth"
                        FROM (
                            VALUES (CAST(1 AS bigint))
                        ) AS t0 ("Value")
                        UNION ALL
                        SELECT t2."Value" + 1 AS "Value", CASE WHEN t2."$depth" < 10 THEN t2."$depth" + 1 ELSE CAST((
                            SELECT 'WITH RECURSIVE: a row deeper than the maximum depth of 10'
                        ) AS bigint) END AS "$depth"
                        FROM t1 AS t2
                        WHERE t2."Value" < 5
                    )
                    SELECT t1."Value"
                    FROM t1
                    WHERE (SELECT COUNT(*) FROM t1) > 0
                ) AS t3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsAOneElementSeedThatIsNotReadWithoutFrom()
    {
        int[] seven = [7];

        Expression query = Trees
            .WithRecursive(
                seven.AsQueryable().Select(x => 1),
                level => level.Where(x => x < 3).Select(x => x + 1)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t2."Value"
                FROM (
                    WITH RECURSIVE t0 AS (
                        SELECT CAST(1 AS integer) AS "Value"
                        UNION ALL
                        SELECT t1."Value" + 1 AS "Value"
                        FROM t0 AS t1
                        WHERE t1."Value" < 3
                    )
                    SELECT t0."Value"
                    FROM t0
                ) AS t2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsAWindowAsSeed()
    {
        Expression query = Trees
            .WithRecursive(
                Trees.Over(Orders, null, null, null, (o, w) => w),
                level => level
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "A window or the rows of its frame cannot be projected",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsTheRowsOfAFrameAsSeed()
    {
        Expression query = Trees
            .WithRecursive(
                Trees.Over(Orders, null, null, null, (o, w) => w.Rows),
                level => level
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "A window or the rows of its frame cannot be projected",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsTheGroupOfAGroupJoinAsSeed()
    {
        Expression query = Trees
            .WithRecursive(
                Customers.GroupJoin(Orders, c => c.Id, o => o.CustomerId, (c, os) => os),
                level => level
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "The group of a GroupJoin can only be aggregated or flattened",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
