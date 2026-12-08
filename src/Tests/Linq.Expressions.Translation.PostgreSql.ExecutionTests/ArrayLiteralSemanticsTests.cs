namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// An array of arrays of one length is an array of two dimensions in PostgreSQL, as
// is an array of two dimensions of .NET, row by row.
[Collection(SharedDatabase.Name)]
public sealed class ArrayLiteralSemanticsTests(Database database)
{
    [Fact]
    public void ReadsArrayOfTwoDimensionsRowByRow()
    {
        int[,] matrix =
        {
            { 1, 2, 3 },
            { 4, 5, 6 },
        };

        database.AssertSameRows(Customers.Select(c => new { c.Id, Matrix = matrix }));
    }

    [Fact]
    public void ReadsArrayOfThreeDimensions()
    {
        string[,,] cube =
        {
            {
                { "a", "b" },
                { "c", "d" },
            },
        };

        database.AssertSameRows(Customers.Select(c => new { c.Id, Cube = cube }));
    }
}
