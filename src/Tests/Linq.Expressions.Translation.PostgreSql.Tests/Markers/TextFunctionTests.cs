using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// The text functions of PostgreSqlText: the case mappings of Unicode with the
// collation that has them, written back in the collation of the database, the removal
// of ranges of characters, and LPAD, RPAD and SPLIT_PART as PostgreSQL computes them.
public sealed record TextFunctionTests
{
    private static readonly (Rune First, Rune Last)[] Marks =
    [
        (new Rune(0x300), new Rune(0x36f)),
        (new Rune(0x591), new Rune(0x591)),
        (new Rune(0x1e000), new Rune(0x1e006)),
    ];

    [Fact]
    public void MapsCaseWithTheUnicodeCollation()
    {
        Expression query = Customers
            .Select(c => new
            {
                Upper = PostgreSqlText.Upper(c.Name),
                Lower = PostgreSqlText.Lower(c.Name),
                Folded = PostgreSqlText.Casefold(c.Name),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT UPPER(t0."Name" COLLATE "pg_unicode_fast") COLLATE "default" AS "Upper", LOWER(t0."Name" COLLATE "pg_unicode_fast") COLLATE "default" AS "Lower", CASEFOLD(t0."Name" COLLATE "pg_unicode_fast") COLLATE "default" AS "Folded"
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void KeepsNullOfNullableText()
    {
        Expression query = Customers
            .Where(c => PostgreSqlText.Casefold(c.Email) != "ann@example.com")
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE CASEFOLD(t0."Email" COLLATE "pg_unicode_fast") COLLATE "default" IS DISTINCT FROM 'ann@example.com'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesMappedTextInAnOrder()
    {
        Expression query = Customers
            .Where(c =>
                PostgreSqlCollation.C.Compare(c.Region, PostgreSqlText.Upper(c.Name)) < 0
            )
            .OrderBy(c => PostgreSqlText.Lower(c.Name), PostgreSqlCollation.C)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Region" COLLATE "C" < UPPER(t0."Name" COLLATE "pg_unicode_fast") COLLATE "default" COLLATE "C"
                ORDER BY LOWER(t0."Name" COLLATE "pg_unicode_fast") COLLATE "default" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesConstantTextToTheDatabase()
    {
        string name = "straße";

        Expression query = Customers
            .Where(c => c.Name == PostgreSqlText.Upper(name))
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Name" = UPPER('straße' COLLATE "pg_unicode_fast") COLLATE "default"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RemovesRangesOfCharacters()
    {
        Expression query = Customers
            .Select(c =>
                PostgreSqlText
                    .RemoveCharacters(c.Name.Normalize(NormalizationForm.FormD), Marks)
                    .Normalize(NormalizationForm.FormC)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT NORMALIZE(REGEXP_REPLACE(NORMALIZE(t0."Name", NFD), '[\u0300-\u036f\u0591-\u0591\U0001e000-\U0001e006]', '', 'g'), NFC)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RemovesNothingWithoutRanges()
    {
        (Rune First, Rune Last)[] none = [];

        Expression query = Customers
            .Select(c => PostgreSqlText.RemoveCharacters(c.Name, none))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Name"
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsReversedRange()
    {
        (Rune First, Rune Last)[] reversed = [(new Rune('z'), new Rune('a'))];

        Expression query = Customers
            .Select(c => PostgreSqlText.RemoveCharacters(c.Name, reversed))
            .Expression;

        NotSupportedException thrown = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "from U+007A to U+0061",
            thrown.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsRangesOfARow()
    {
        (Rune First, Rune Last)[] some = [(new Rune('a'), new Rune('b'))];
        (Rune First, Rune Last)[] other = [(new Rune('c'), new Rune('d'))];

        Expression query = Customers
            .Select(c =>
                PostgreSqlText.RemoveCharacters(c.Name, c.IsActive ? some : other)
            )
            .Expression;

        NotSupportedException thrown = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "'PostgreSqlText.RemoveCharacters'",
            thrown.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void PadsAsPostgreSqlDoes()
    {
        Expression query = Orders
            .Select(o => new
            {
                Left = PostgreSqlText.Lpad(o.Number, o.Quantity, "xy"),
                Right = PostgreSqlText.Rpad(
                    o.Number,
                    Math.Max(o.Quantity, o.Number.Length),
                    "xy"
                ),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LPAD(t0."Number", t0."Quantity", 'xy') AS "Left", RPAD(t0."Number", GREATEST(t0."Quantity", LENGTH(t0."Number")), 'xy') AS "Right"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsAPartOfAText()
    {
        Expression query = Orders
            .Where(o => PostgreSqlText.SplitPart(o.Note, "-", -1) == o.Number)
            .Select(o => PostgreSqlText.SplitPart(o.Number, "-", o.Quantity))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT SPLIT_PART(t0."Number", '-', t0."Quantity")
                FROM "Order" AS t0
                WHERE SPLIT_PART(t0."Note", '-', -1) IS NOT DISTINCT FROM t0."Number"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // SPLIT_PART fails for the number 0, and a padding too long for a text: of
    // constants alone the planner would fold it, and fail before any row.
    [Fact]
    public void DefersAFunctionOfConstantsThatMayFail()
    {
        Expression query = Orders
            .Select(o => o.Id < 0 ? PostgreSqlText.SplitPart("a-b", "-", 0) : o.Number)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN SPLIT_PART((SELECT 'a-b'), '-', 0) ELSE t0."Number" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
