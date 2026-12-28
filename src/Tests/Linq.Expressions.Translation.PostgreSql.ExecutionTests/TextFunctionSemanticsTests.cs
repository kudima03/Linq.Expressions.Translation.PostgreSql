using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The .NET members that are written with LPAD, RPAD and REPEAT.
[Collection(SharedDatabase.Name)]
public sealed class TextFunctionSemanticsTests(Database database)
{
    // The text with a character above U+FFFF is left out: .NET counts it twice.
    [Fact]
    public void PadsWithoutCutting()
    {
        database.AssertSameSequence(
            Customers
                .Where(c => c.Id != 9)
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Spaces = c.Name.PadLeft(6),
                    Left = c.Name.PadLeft(c.Id, '0'),
                    Right = c.Name.PadRight(c.Id, '\''),
                    None = c.Name.PadRight(0),
                })
        );
    }

    [Fact]
    public void PadsToCodePoints()
    {
        object?[] row = Assert.Single(
            database
                .Query(
                    new PostgreSqlQuery(
                        Customers
                            .Where(c => c.Id == 9)
                            .Select(c => c.Name.PadLeft(8, '.'))
                            .Expression
                    ).TextValue
                )
                .Rows
        );

        Assert.Equal([".\U0001F600 smile"], row);
    }

    [Fact]
    public void RepeatsText()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Number = string.Concat(Enumerable.Repeat(o.Number, 3)),
                    Note = string.Concat(Enumerable.Repeat(o.Note, o.Id)),
                    Integer = string.Concat(Enumerable.Repeat(o.Id, 2)),
                    Characters = new string('x', o.Id),
                    None = new string('x', o.Id - o.Id),
                })
        );
    }

    [Fact]
    public void FailsOnNegativeCountWhereReached()
    {
        IQueryable<string>[] queries =
        [
            Orders.Select(o => o.Number.PadLeft(-o.Id)),
            Orders.Select(o => o.Number.PadRight(-1)),
            Orders.Select(o => string.Concat(Enumerable.Repeat(o.Number, -o.Id))),
            Orders.Select(o => new string('x', -o.Id)),
        ];

        foreach (IQueryable<string> query in queries)
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                new EnumerableQuery<string>(InMemory.Rewrite(query.Expression)).ToList()
            );
            XunitException exception = Assert.Throws<XunitException>(() =>
                database.Query(new PostgreSqlQuery(query.Expression).TextValue)
            );
            Assert.Contains(
                "cannot be negative",
                exception.Message,
                StringComparison.Ordinal
            );
        }
        database.AssertSameRows(
            Orders.Select(o => o.Id < 0 ? o.Number.PadRight(-1) : o.Number)
        );
    }
}
