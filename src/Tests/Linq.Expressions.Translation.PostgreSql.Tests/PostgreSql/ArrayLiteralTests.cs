namespace Linq.Expressions.Translation.PostgreSql.Tests.PostgreSql;

// An array of PostgreSQL has its dimensions, each of one length. An array of arrays
// is an array of two dimensions, as is an array of two dimensions row by row; rows of
// different lengths or a null row have no equivalent, and an array with no element in
// a dimension holds nothing.
public sealed record ArrayLiteralTests
{
    [Fact]
    public void RendersArrayOfArraysOfOneLength()
    {
        int[][] rows =
        [
            [1, 2],
            [3, 4],
        ];
        Expression query = Orders.Select(o => new { o.Id, Rows = rows }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", ARRAY[ARRAY[1, 2], ARRAY[3, 4]] AS "Rows"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RendersArrayOfTwoDimensionsRowByRow()
    {
        int[,] matrix =
        {
            { 1, 2, 3 },
            { 4, 5, 6 },
        };
        Expression query = Orders.Select(o => new { o.Id, Matrix = matrix }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", ARRAY[ARRAY[1, 2, 3], ARRAY[4, 5, 6]] AS "Matrix"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RendersArrayOfThreeDimensions()
    {
        string?[,,] cube =
        {
            {
                { "a", null },
                { "c", "d" },
            },
        };
        Expression query = Orders.Select(o => new { o.Id, Cube = cube }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", ARRAY[ARRAY[ARRAY['a', NULL], ARRAY['c', 'd']]] AS "Cube"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RendersArrayOfArraysOfTwoDimensions()
    {
        long[][,] blocks =
        [
            new long[,]
            {
                { 1, 2 },
            },
            new long[,]
            {
                { 3, 4 },
            },
        ];
        Expression query = Orders.Select(o => new { o.Id, Blocks = blocks }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", ARRAY[ARRAY[ARRAY[1, 2]], ARRAY[ARRAY[3, 4]]] AS "Blocks"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A byte[] is a bytea, a value of any length.
    [Fact]
    public void RendersArrayOfByteArraysOfAnyLength()
    {
        byte[][] blobs =
        [
            [1],
            [2, 3],
            [],
        ];
        Expression query = Orders.Select(o => new { o.Id, Blobs = blobs }).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", ARRAY[BYTEA '\x01', BYTEA '\x0203', BYTEA '\x'] AS "Blobs"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RendersArrayOfEmptyArraysAsEmpty()
    {
        int[][] rows =
        [
            [],
            [],
        ];
        int[,] matrix = new int[2, 0];
        int[][] none = [];
        Expression query = Orders
            .Where(o => o.Tags.Length > rows.Length)
            .Select(o => new
            {
                o.Id,
                Rows = rows,
                Matrix = matrix,
                None = none,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", '{}' AS "Rows", '{}' AS "Matrix", '{}' AS "None"
                FROM "Order" AS t0
                WHERE CARDINALITY(t0."Tags") > 2
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsArrayOfArraysOfDifferentLengths()
    {
        int[][] rows =
        [
            [1, 2],
            [3],
        ];
        Expression query = Orders.Select(o => new { o.Id, Rows = rows }).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "not all of one length",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsArrayOfArraysOfDifferentDepths()
    {
        int[][][] rows =
        [
            [
                [1],
                [2],
            ],
            [
                [3, 4],
                [5, 6],
            ],
        ];
        Expression query = Orders.Select(o => new { o.Id, Rows = rows }).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "not all of one length",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsArrayWithANullArray()
    {
        int[]?[] rows =
        [
            [1, 2],
            null,
        ];
        Expression query = Orders.Select(o => new { o.Id, Rows = rows }).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("or of a null one", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsArrayOfAnEmptyAndAFilledArray()
    {
        int[][] rows =
        [
            [],
            [1],
        ];
        Expression query = Orders.Select(o => new { o.Id, Rows = rows }).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "not all of one length",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
