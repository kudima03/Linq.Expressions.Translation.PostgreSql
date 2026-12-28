using System.Text.RegularExpressions;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// PostgreSqlRegex marks PostgreSQL's own regular expressions, matched in the "C"
// collation, whose classes are ASCII, whatever the locale of the database.
public sealed record RegexTests
{
    [Fact]
    public void FiltersByAMatch()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Name" COLLATE "C" ~ '^\w+$'
                """
            ),
            Translated(
                Customers
                    .Where(c => PostgreSqlRegex.RegexpLike(c.Name, @"^\w+$"))
                    .Select(c => c.Id)
            )
        );
    }

    [Fact]
    public void ReadsAMatchOfANullableTextAsFalseForNull()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(t0."Email" COLLATE "C" ~ '@', FALSE) AS "Matched",
                NOT COALESCE(t0."Email" COLLATE "C" ~ '@', FALSE) AS "Unmatched"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c => new
                {
                    Matched = PostgreSqlRegex.RegexpLike(c.Email, "@"),
                    Unmatched = !PostgreSqlRegex.RegexpLike(c.Email, "@"),
                })
            )
        );
    }

    [Fact]
    public void ExtractsTheFirstMatchInTheCollationOfTheDatabase()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT REGEXP_SUBSTR(t0."Name" COLLATE "C", '\d+') COLLATE "default" AS "Match",
                REGEXP_SUBSTR(t0."Name" COLLATE "C", '(\d)(\d)', 1, 1, '', 2) COLLATE "default" AS "Group"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c => new
                {
                    Match = PostgreSqlRegex.RegexpSubstr(c.Name, @"\d+"),
                    Group = PostgreSqlRegex.RegexpSubstr(c.Name, @"(\d)(\d)", 2),
                })
            )
        );
    }

    // Nothing may match, whatever the text.
    [Fact]
    public void ExtractsANullableText()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE (REGEXP_SUBSTR(t0."Name" COLLATE "C", 'a') COLLATE "default" IS NULL)
                OR (REGEXP_SUBSTR(t0."Name" COLLATE "C", 'b') COLLATE "default" IS DISTINCT FROM t0."Name")
                """
            ),
            Translated(
                Customers
                    .Where(c =>
                        PostgreSqlRegex.RegexpSubstr(c.Name, "a") == null
                        || PostgreSqlRegex.RegexpSubstr(c.Name, "b") != c.Name
                    )
                    .Select(c => c.Id)
            )
        );
    }

    [Fact]
    public void ReplacesEveryMatch()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT REGEXP_REPLACE(t0."Name" COLLATE "C", '(a)(b)', '\2\1', 'g') COLLATE "default"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c =>
                    PostgreSqlRegex.RegexpReplace(c.Name, "(a)(b)", @"\2\1")
                )
            )
        );
    }

    // Doubled backslashes make a computed replacement literal.
    [Fact]
    public void ReplacesByAComputedText()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT REGEXP_REPLACE(t0."Name" COLLATE "C", 'a', REPLACE(t0."Region", '\', '\\'), 'g') COLLATE "default"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c =>
                    PostgreSqlRegex.RegexpReplace(
                        c.Name,
                        "a",
                        c.Region.Replace(@"\", @"\\")
                    )
                )
            )
        );
    }

    // Two explicit collations may not meet in one function.
    [Fact]
    public void GivesACollatedOperandTheCollationOfTheMatch()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT REGEXP_REPLACE(
                REGEXP_REPLACE(t0."Name" COLLATE "C", 'a', 'b', 'g') COLLATE "default" COLLATE "C", 'c',
                REGEXP_SUBSTR(t0."Region" COLLATE "C", 'd') COLLATE "default" COLLATE "C", 'g'
                ) COLLATE "default"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c =>
                    PostgreSqlRegex.RegexpReplace(
                        PostgreSqlRegex.RegexpReplace(c.Name, "a", "b"),
                        "c",
                        PostgreSqlRegex.RegexpSubstr(c.Region, "d")!
                    )
                )
            )
        );
    }

    // The pattern is a value like any other: captured and computed in memory, or
    // read from the row.
    [Fact]
    public void TakesAnyPattern()
    {
        string digits = @"\d";
        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Name" COLLATE "C" ~ '^\d+$' AS "Captured",
                COALESCE(t0."Name" COLLATE "C" ~ t0."Email", FALSE) AS "Read"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c => new
                {
                    Captured = PostgreSqlRegex.RegexpLike(c.Name, "^" + digits + "+$"),
                    Read = PostgreSqlRegex.RegexpLike(c.Name, c.Email!),
                })
            )
        );
    }

    // A control character is written as an escape of the literal, where the
    // backslashes of the pattern are doubled.
    [Fact]
    public void EscapesThePattern()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Name" COLLATE "C" ~ E'\\d\t''s'
                """
            ),
            Translated(
                Customers
                    .Where(c => PostgreSqlRegex.RegexpLike(c.Name, "\\d\t's"))
                    .Select(c => c.Id)
            )
        );
    }

    // On constants alone the call is still PostgreSQL's to compute.
    [Fact]
    public void KeepsACallOnConstants()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE 'abc' COLLATE "C" ~ 'b'
                """
            ),
            Translated(
                Customers
                    .Where(c => PostgreSqlRegex.RegexpLike("abc", "b"))
                    .Select(c => c.Id)
            )
        );
    }

    [Fact]
    public void ReadsANullConstantAsNull()
    {
        string? none = null;
        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(t0."Name" COLLATE "C" ~ NULL, FALSE) AS "Like",
                REGEXP_REPLACE(t0."Name" COLLATE "C", 'a', NULL, 'g') COLLATE "default" IS NULL AS "Missing"
                FROM "Customer" AS t0
                """
            ),
            Translated(
                Customers.Select(c => new
                {
                    Like = PostgreSqlRegex.RegexpLike(c.Name, none!),
                    Missing = PostgreSqlRegex.RegexpReplace(c.Name, "a", none!) == null,
                })
            )
        );
    }

    [Fact]
    public void GroupsByAnExtractedText()
    {
        Assert.Equal(
            Sql.Valid(
                """
                SELECT REGEXP_SUBSTR(t0."Email" COLLATE "C", '@(.+)$', 1, 1, '', 1) COLLATE "default" AS "Domain",
                CAST(COUNT(*) AS integer) AS "Count"
                FROM "Customer" AS t0
                GROUP BY REGEXP_SUBSTR(t0."Email" COLLATE "C", '@(.+)$', 1, 1, '', 1) COLLATE "default"
                """
            ),
            Translated(
                Customers
                    .GroupBy(c => PostgreSqlRegex.RegexpSubstr(c.Email, "@(.+)$", 1))
                    .Select(g => new { Domain = g.Key, Count = g.Count() })
            )
        );
    }

    // .NET's regular expressions are another dialect, which PostgreSQL has not.
    [Fact]
    public void RejectsTheRegularExpressionsOfDotNet()
    {
        _ = Assert.Throws<NotSupportedException>(() =>
            Translated(Customers.Where(c => Regex.IsMatch(c.Name, c.Region)))
        );
    }

    private static string Translated(IQueryable query)
    {
        return new PostgreSqlQuery(query.Expression).TextValue;
    }
}
