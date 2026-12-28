using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The text functions of PostgreSqlText and the .NET members that are written with
// LPAD, RPAD and REPEAT.
[Collection(SharedDatabase.Name)]
public sealed class TextFunctionSemanticsTests(Database database)
{
    private static readonly (Rune First, Rune Last)[] Marks =
    [
        (new Rune(0x300), new Rune(0x36f)),
        (new Rune(0x1f600), new Rune(0x1f600)),
    ];

    // The rows of "Customer" replaced with one for every code point but NUL and the
    // surrogates, which no text of PostgreSQL holds; the name is computed from "c".
    private static string OverCodePoints(string name, Expression query)
    {
        return "WITH \"Customer\" (\"Id\", \"Name\") AS (SELECT c, "
            + name
            + " FROM GENERATE_SERIES(1, 1114111) AS c WHERE c NOT BETWEEN 55296 AND 57343) "
            + new PostgreSqlQuery(query).TextValue;
    }

    // One line per row: the code point and the UTF-8 bytes of each text, as uppercase
    // hexadecimal digits, separated by semicolons.
    private static string Digest(ResultSet result)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (object?[] row in result.Rows)
        {
            string line = string.Join(
                ";",
                row.Skip(1)
                    .Select(text =>
                        Convert.ToHexString(Encoding.UTF8.GetBytes((string)text!))
                    )
                    .Prepend(((int)row[0]!).ToString("X", CultureInfo.InvariantCulture))
            );
            hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // The digest of the full mappings of the Unicode Character Database 16.0
    // (UnicodeData.txt, the unconditional ones of SpecialCasing.txt, and the statuses C
    // and F of CaseFolding.txt), and the same of str.upper, str.lower and str.casefold
    // of a Python whose unicodedata.unidata_version is 16.0.0.
    [Fact]
    public void MapsEveryCodePointAsUnicodeDoes()
    {
        string sql = OverCodePoints(
            "CHR(c)",
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Upper = PostgreSqlText.Upper(c.Name),
                    Lower = PostgreSqlText.Lower(c.Name),
                    Folded = PostgreSqlText.Casefold(c.Name),
                })
                .Expression
        );

        Assert.Equal(
            "23E9F945556E7085D53945F1071C0E471368EE7E4A673D44D812CC60D95D03AA",
            Digest(database.Query(sql))
        );
    }

    // Final_Sigma, the one rule that reads the text around a character and no language:
    // every code point after and before a capital sigma, with and without a letter
    // beyond it, so that the ones it skips and the ones that make a word are all told
    // apart. The digest is that of the same sources.
    [Fact]
    public void EndsWordsWithFinalSigmaAsUnicodeDoes()
    {
        string sql = OverCodePoints(
            "'AΣ' || CHR(c) || 'A ' || CHR(c) || 'Σ A' || CHR(c) || 'Σ AΣ' || CHR(c)",
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new { c.Id, Lower = PostgreSqlText.Lower(c.Name) })
                .Expression
        );

        Assert.Equal(
            "78E19EEC3072764D5B4F7B70961D74438E2538842534BF38D78794FEFDCBEEDE",
            Digest(database.Query(sql))
        );
    }

    [Fact]
    public void MapsTextWithoutLanguage()
    {
        string[] names = ["straße", "ŉ ﬁ", "ΌΣΟΣ ΟΔΟΣ", "İIıi", "ǅ", "ᾳ"];

        object?[] row = Assert.Single(
            database
                .Query(
                    new PostgreSqlQuery(
                        Customers
                            .Where(c => c.Id == 1)
                            .Select(c => new
                            {
                                Sharp = PostgreSqlText.Upper(names[0]),
                                Ligature = PostgreSqlText.Upper(names[1]),
                                Sigma = PostgreSqlText.Lower(names[2]),
                                FoldedSigma = PostgreSqlText.Casefold(names[2]),
                                UpperI = PostgreSqlText.Upper(names[3]),
                                LowerI = PostgreSqlText.Lower(names[3]),
                                FoldedI = PostgreSqlText.Casefold(names[3]),
                                Titled = PostgreSqlText.Upper(names[4]),
                                Iota = PostgreSqlText.Upper(names[5]),
                                Missing = PostgreSqlText.Upper(null),
                            })
                            .Expression
                    ).TextValue
                )
                .Rows
        );

        Assert.Equal(
            [
                "STRASSE",
                "\u02bcN FI",
                "όσος οδος",
                "όσοσ οδοσ",
                "\u0130III",
                "i\u0307i\u0131i",
                "i\u0307i\u0131i",
                "Ǆ",
                "ΑΙ",
                null,
            ],
            row
        );
    }

    // The value of a case mapping has the collation of the database again: an ordinal
    // comparison and order may collate it, and a text beside it another one.
    [Fact]
    public void ComparesMappedTextInAnyOrder()
    {
        IReadOnlyList<object?[]> rows = database
            .Query(
                new PostgreSqlQuery(
                    Customers
                        .Where(c =>
                            PostgreSqlCollation.C.Compare(
                                PostgreSqlText.Upper(c.Region),
                                PostgreSqlText.Upper(c.Name)
                            ) > 0
                            && string.CompareOrdinal(c.Name, PostgreSqlText.Lower(c.Name))
                                < 0
                            && PostgreSqlText.Casefold(c.Name).StartsWith("a")
                        )
                        .OrderBy(
                            c => PostgreSqlText.Lower(c.Email),
                            StringComparer.Ordinal
                        )
                        .Select(c => c.Id)
                        .Expression
                ).TextValue
            )
            .Rows;

        Assert.Equal([12, 1], rows.Select(row => (int)row[0]!));
    }

    [Fact]
    public void RemovesCharactersByCodePoint()
    {
        database.AssertSameSequence(
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Name = PostgreSqlText
                        .RemoveCharacters(
                            c.Name.Normalize(NormalizationForm.FormD),
                            Marks
                        )
                        .Normalize(NormalizationForm.FormC),
                    Email = PostgreSqlText.RemoveCharacters(c.Email, Marks),
                })
        );
    }

    // Every ASCII character is written so that it stands for itself in a bracket
    // expression, a bracket, a caret, a hyphen and a backslash included.
    [Fact]
    public void RemovesCharactersWithAMeaningInAPattern()
    {
        (Rune First, Rune Last)[] signs =
        [
            (new Rune('\0'), new Rune('\u0001')),
            (new Rune('['), new Rune('^')),
            (new Rune('-'), new Rune('-')),
            (new Rune(' '), new Rune(' ')),
            (new Rune('%'), new Rune('\'')),
        ];

        database.AssertSameSequence(
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Name = PostgreSqlText.RemoveCharacters(c.Name + "[a]-^\\b", signs),
                })
        );
    }

    [Fact]
    public void PadsByCodePointAndCuts()
    {
        database.AssertSameSequence(
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Left = PostgreSqlText.Lpad(c.Name, c.Id, "x\U0001F600"),
                    Right = PostgreSqlText.Rpad(c.Name, c.Id, "x\U0001F600"),
                    Negative = PostgreSqlText.Lpad(c.Name, -c.Id, "x"),
                    Unfilled = PostgreSqlText.Rpad(c.Name, 50, string.Empty),
                    Email = PostgreSqlText.Lpad(c.Email, 25, c.Region),
                })
        );
    }

    [Theory]
    [InlineData("-")]
    [InlineData("a")]
    [InlineData("aa")]
    [InlineData("\U0001F600")]
    [InlineData("")]
    public void ReadsPartsOfText(string delimiter)
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    First = PostgreSqlText.SplitPart(o.Number, delimiter, 1),
                    Second = PostgreSqlText.SplitPart(o.Number, delimiter, 2),
                    Last = PostgreSqlText.SplitPart(o.Number, delimiter, -1),
                    Computed = PostgreSqlText.SplitPart(
                        "-aaa-a\U0001F600a" + o.Number,
                        delimiter,
                        o.Id - 20 == 0 ? 1 : o.Id - 20
                    ),
                    Note = PostgreSqlText.SplitPart(o.Note, delimiter, 1),
                })
        );
    }

    [Fact]
    public void FailsOnPartZeroOnlyWhereItIsReached()
    {
        database.AssertSameRows(
            Orders.Select(o =>
                o.Id < 0 ? PostgreSqlText.SplitPart("a-b", "-", 0) : o.Number
            )
        );
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(
                new PostgreSqlQuery(
                    Orders
                        .Select(o => PostgreSqlText.SplitPart(o.Number, "-", 0))
                        .Expression
                ).TextValue
            )
        );

        Assert.Contains(
            "field position must not be zero",
            exception.Message,
            StringComparison.Ordinal
        );
    }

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
