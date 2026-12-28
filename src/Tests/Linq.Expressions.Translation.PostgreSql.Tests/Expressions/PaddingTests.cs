namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// PadLeft, PadRight and the repetition of a text. LPAD and RPAD cut a text longer
// than the width, so the length is at least that of the text, and all three take a
// negative count for none, where .NET throws: the statement fails.
public sealed record PaddingTests
{
    [Fact]
    public void PadsToConstantWidth()
    {
        Expression query = Customers
            .Select(c => new
            {
                Spaces = c.Name.PadLeft(10),
                Left = c.Name.PadLeft(10, '0'),
                Right = c.Name.PadRight(10, '.'),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LPAD(t0."Name", GREATEST(10, LENGTH(t0."Name")), ' ') AS "Spaces", LPAD(t0."Name", GREATEST(10, LENGTH(t0."Name")), '0') AS "Left", RPAD(t0."Name", GREATEST(10, LENGTH(t0."Name")), '.') AS "Right"
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnNegativeComputedWidth()
    {
        Expression query = Orders.Select(o => o.Number.PadRight(o.Quantity)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT RPAD(t0."Number", GREATEST(CASE WHEN t0."Quantity" < 0 THEN CAST((SELECT 'PadRight: the width cannot be negative.') AS integer) ELSE t0."Quantity" END, LENGTH(t0."Number")), ' ')
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnNegativeConstantWidth()
    {
        Expression query = Orders
            .Select(o => o.Id < 0 ? o.Number.PadLeft(-1) : o.Number)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN LPAD(t0."Number", GREATEST(CAST((SELECT 'PadLeft: the width cannot be negative.') AS integer), LENGTH(t0."Number")), ' ') ELSE t0."Number" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RepeatsText()
    {
        Expression query = Orders
            .Select(o => new
            {
                Twice = string.Concat(Enumerable.Repeat(o.Number, 2)),
                Counted = string.Concat(Enumerable.Repeat("ab", o.Quantity)),
                Nullable = string.Concat(Enumerable.Repeat(o.Note, 2)),
                Numbers = string.Concat(Enumerable.Repeat(o.Quantity, 2)),
                Characters = new string('x', o.Quantity),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT REPEAT(t0."Number", 2) AS "Twice", REPEAT('ab', CASE WHEN t0."Quantity" < 0 THEN CAST((SELECT 'Repeat: the count cannot be negative.') AS integer) ELSE t0."Quantity" END) AS "Counted", REPEAT(COALESCE(t0."Note", ''), 2) AS "Nullable", REPEAT(CAST(t0."Quantity" AS text), 2) AS "Numbers", REPEAT('x', CASE WHEN t0."Quantity" < 0 THEN CAST((SELECT 'Repeat: the count cannot be negative.') AS integer) ELSE t0."Quantity" END) AS "Characters"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ConcatenatesRepeatedText()
    {
        Expression query = Orders
            .Select(o => string.Concat(Enumerable.Repeat("- ", 3)) + o.Number)
            .Where(line =>
                line + string.Concat(Enumerable.Repeat(line, 2)) != string.Empty
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT '- - - ' || t0."Number"
                FROM "Order" AS t0
                WHERE ('- - - ' || t0."Number" || REPEAT('- - - ' || t0."Number", 2)) <> ''
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsRepeatedValueWithAnotherFormat()
    {
        Expression query = Orders
            .Select(o => string.Concat(Enumerable.Repeat(o.CreatedAt, 2)))
            .Expression;

        _ = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The part of an index past the last one throws in .NET and is empty in
    // PostgreSQL: SPLIT_PART is a marker of its own, PostgreSqlText.SplitPart.
    [Fact]
    public void RejectsElementOfSplit()
    {
        char[] separators = ['-'];

        Expression query = Orders.Select(o => o.Number.Split(separators)[1]).Expression;

        _ = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
    }
}
