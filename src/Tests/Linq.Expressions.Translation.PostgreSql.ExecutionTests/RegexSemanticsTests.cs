using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// PostgreSqlRegex computes what PostgreSQL's advanced regular expressions do in the
// "C" collation: what .NET's Regex does for the patterns both read alike, and what is
// written here where they differ.
[Collection(SharedDatabase.Name)]
public sealed class RegexSemanticsTests(Database database)
{
    private static readonly string[] Texts =
    [
        "",
        "a",
        "b",
        "ab",
        "abb",
        "aabbab",
        "a b",
        "a\nb",
        "a\n",
        "Ab_1-é 22",
        "a$1b",
        "a\\1b",
        "'\t\r\v\f'",
        "ann@example.com",
    ];

    // Greedy quantifiers of single characters and no alternation: the first match of
    // a backtracking matcher is the longest one, its groups included.
    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("a*")]
    [InlineData("b+")]
    [InlineData("x*")]
    [InlineData("a?b")]
    [InlineData("ab{2}")]
    [InlineData("b{1,}")]
    [InlineData("[ab]{1,2}")]
    [InlineData(@"\d+")]
    [InlineData(@"\D+")]
    [InlineData(@"\w+")]
    [InlineData(@"\W+")]
    [InlineData(@"\s+")]
    [InlineData(@"\S+")]
    [InlineData(@"[\d_]+")]
    [InlineData(@"[^\w]+")]
    [InlineData(@"[\W\d]+")]
    [InlineData(@"[^\n]+")]
    [InlineData(@"[\s\S]+")]
    [InlineData(@"[a\-\]\\$^é]+")]
    [InlineData("^a")]
    [InlineData("b$")]
    [InlineData("^$")]
    [InlineData("^")]
    [InlineData("$")]
    [InlineData(@"\ya")]
    [InlineData(@"b\y")]
    [InlineData(@"\y")]
    [InlineData(@"\Yb")]
    [InlineData(@"\\1")]
    [InlineData(@"\$1")]
    [InlineData(@"[\t\r]")]
    [InlineData("(?:a)(?:b)")]
    public void MatchesAsDotNetWhereTheDialectsAgree(string pattern)
    {
        database.AssertSameRows(
            Texts
                .AsQueryable()
                .Select(text => new
                {
                    Text = text,
                    Like = PostgreSqlRegex.RegexpLike(text, pattern),
                    Unlike = !PostgreSqlRegex.RegexpLike(text, pattern),
                    Match = PostgreSqlRegex.RegexpSubstr(text, pattern),
                    Whole = PostgreSqlRegex.RegexpSubstr(text, pattern, 0),
                    Marked = PostgreSqlRegex.RegexpReplace(text, pattern, @"<\&>"),
                    Removed = PostgreSqlRegex.RegexpReplace(text, pattern, ""),
                })
        );
    }

    [Theory]
    [InlineData("(a*)(b*)")]
    [InlineData("(a)(b)")]
    [InlineData("([ab]+)(b)")]
    [InlineData("(a(b?))")]
    [InlineData(@"([^@]+)@(.+)$")]
    [InlineData("(b)?(a)")]
    [InlineData("^(?:(a)b)?([ab]*)$")]
    public void ReadsGroupsAsDotNetWhereTheDialectsAgree(string pattern)
    {
        database.AssertSameRows(
            Texts
                .AsQueryable()
                .Select(text => new
                {
                    Text = text,
                    First = PostgreSqlRegex.RegexpSubstr(text, pattern, 1),
                    Second = PostgreSqlRegex.RegexpSubstr(text, pattern, 2),
                    Swapped = PostgreSqlRegex.RegexpReplace(text, pattern, @"\2$1\\1\1"),
                })
        );
    }

    // Whether a pattern matches does not depend on which match is taken, so an
    // alternation and a lazy quantifier are the same to it; nor does the match of a
    // pattern that has to reach the end.
    [Theory]
    [InlineData("a|ab")]
    [InlineData("a+?b|b")]
    [InlineData("^(?:a??|a|ab)$")]
    [InlineData("^(?:a|ab)(?:b|bab)??$")]
    [InlineData("(?:(?:a|b)+?a)+$")]
    public void FindsAMatchWhicheverItIs(string pattern)
    {
        database.AssertSameRows(
            Texts
                .AsQueryable()
                .Select(text => new
                {
                    Text = text,
                    Like = PostgreSqlRegex.RegexpLike(text, pattern),
                    Anchored = PostgreSqlRegex.RegexpSubstr(text, "(?:" + pattern + ")$"),
                })
        );
    }

    [Fact]
    public void MatchesAColumn()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Like = PostgreSqlRegex.RegexpLike(o.Note, "[a-z]"),
                    Unlike = !PostgreSqlRegex.RegexpLike(o.Note, "[a-z]"),
                    Word = PostgreSqlRegex.RegexpSubstr(o.Note, "[A-Za-z]+"),
                    Dashed = PostgreSqlRegex.RegexpReplace(o.Note, @"\s", "-"),
                    Literal = PostgreSqlRegex.RegexpReplace(
                        o.Number,
                        "[0-9]",
                        (o.Note ?? "").Replace(@"\", @"\\")
                    ),
                })
        );
        database.AssertSameRows(
            Orders
                .Where(o => !PostgreSqlRegex.RegexpLike(o.Note, "[a-z]"))
                .Select(o => o.Id)
        );
    }

    // The database is one of C.UTF-8, whose classes are those of Unicode; the letters
    // read from a match are its letters again.
    [Fact]
    public void KnowsOnlyAsciiWhateverTheDatabase()
    {
        Assert.Equal(
            [true, true, true],
            Row(@"SELECT 'é' ~ '^\w$', E'\u2003' ~ '^\s$', 'É' ~ '(?i)^é$'")
        );
        Assert.Equal(
            [false, false, false, false, true, true, true, "É"],
            Row(
                One("é")
                    .Select(text => new
                    {
                        Letter = PostgreSqlRegex.RegexpLike(text, @"\w|[[:alpha:]]"),
                        Digit = PostgreSqlRegex.RegexpLike(text + "٣", @"\d"),
                        Space = PostgreSqlRegex.RegexpLike(text + "\u2003\u0085", @"\s"),
                        Folded = PostgreSqlRegex.RegexpLike(text, "(?i)É"),
                        AsciiFolded = PostgreSqlRegex.RegexpLike(text + "a", "(?i)A"),
                        Bounded = PostgreSqlRegex.RegexpLike("a" + text, @"a\y"),
                        Itself = PostgreSqlRegex.RegexpLike(text, "^[è-ê]$"),
                        Upper = PostgreSqlRegex.RegexpSubstr(text, ".")!.ToUpper(),
                    })
            )
        );
    }

    [Fact]
    public void MatchesByCodePoint()
    {
        Assert.Equal(
            [true, true, true, "😀", "-😀-é-"],
            Row(
                One("😀é")
                    .Select(text => new
                    {
                        Two = PostgreSqlRegex.RegexpLike(text, "^.{2}$"),
                        Ranged = PostgreSqlRegex.RegexpLike(text, "^[😀-😂]"),
                        Other = PostgreSqlRegex.RegexpLike(text, @"^\W[^a]$"),
                        First = PostgreSqlRegex.RegexpSubstr(text, "."),
                        Between = PostgreSqlRegex.RegexpReplace(text, "x*", "-"),
                    })
            )
        );
    }

    // The longest alternative, and an expression greedy or not as its first
    // quantifier is, unless an alternation, which is greedy, holds it.
    [Theory]
    [InlineData("ab", "a|ab", 0, "ab")]
    [InlineData("ab", "(a|ab)(b?)", 1, "ab")]
    [InlineData("ab", "^(a|ab)(b?)$", 1, "ab")]
    [InlineData("ab", "a?(?:ab)?", 0, "ab")]
    [InlineData("aaa", "a+?", 0, "a")]
    [InlineData("aaa", "a+?|b", 0, "aaa")]
    [InlineData("aaa", "a+?a*", 0, "a")]
    [InlineData("aabb", "a*?b*", 0, "")]
    [InlineData("xaaa", "x*a+?", 0, "xaaa")]
    [InlineData("xaaa", "xa+?", 0, "xa")]
    [InlineData("aXbXc", "(.*?)X.*", 0, "aX")]
    [InlineData("aXbXc", "^(.*?)X(.*)$", 1, "a")]
    [InlineData("aXbXc", "^(.*?)X(.*)$", 2, "bXc")]
    public void TakesTheLongestAlternativeAndTheFirstPreference(
        string text,
        string pattern,
        int subexpression,
        string expected
    )
    {
        Assert.Equal(expected, Substr(text, pattern, subexpression));
    }

    // A group is NULL when it took no part, in the last repetition too, and an empty
    // text when it matched one.
    [Theory]
    [InlineData("b", "(a)?b", 1, null)]
    [InlineData("b", "(a*)b", 1, "")]
    [InlineData("b", "(a)|b", 1, null)]
    [InlineData("ab", "(?:(a)|b)+", 1, null)]
    [InlineData("ab", "(a|b)+", 1, "b")]
    [InlineData("aba", "(a(b)?)+", 2, null)]
    [InlineData("a", "(a?)*", 1, "a")]
    [InlineData("a", "(a?)+", 1, "")]
    [InlineData("aab", "(a+)+b", 1, "a")]
    [InlineData("c", "(a)", 1, null)]
    [InlineData("ab", "(a)", 2, null)]
    [InlineData("ab", "a", 1, "a")]
    [InlineData("ab", "a", 2, null)]
    public void ReadsAGroupThatTookNoPartAsNull(
        string text,
        string pattern,
        int subexpression,
        string? expected
    )
    {
        Assert.Equal(expected, Substr(text, pattern, subexpression));
    }

    [Theory]
    [InlineData("a\nb", "a.b", true)]
    [InlineData("a\nb", "a[^x]b", true)]
    [InlineData("a\nb", @"a[^\n]b", false)]
    [InlineData("a\nb", "(?p)a.b", false)]
    [InlineData("a\nb", "(?p)a[^x]b", false)]
    [InlineData("a\n", "a$", false)]
    [InlineData("a\n", @"a\Z", false)]
    [InlineData("a\nb", "a$", false)]
    [InlineData("a\nb", "^b", false)]
    [InlineData("a\nb", "(?n)^b", true)]
    [InlineData("a b", @"a\b", false)]
    [InlineData("a\b", @"a\b", true)]
    [InlineData(@"a\", @"a\B", true)]
    [InlineData("a b", @"\ma\M", true)]
    [InlineData("", @"\y", false)]
    [InlineData("", @"\Y", true)]
    [InlineData("aa", @"(a)\1", true)]
    [InlineData("ab", "a(?=b)", true)]
    [InlineData("ab", "(?<!a)b", false)]
    [InlineData("a{,3}", "a{,3}", true)]
    [InlineData("a]b}", "a]b}", true)]
    [InlineData("]", "[]]", true)]
    [InlineData("-", @"[\w-]", true)]
    [InlineData("a.b", "***=a.b", true)]
    [InlineData("axb", "***=a.b", false)]
    [InlineData("A", "(?i)a", true)]
    [InlineData("A", "a", false)]
    public void ReadsThePatternAsPostgreSqlDoes(
        string text,
        string pattern,
        bool expected
    )
    {
        Assert.Equal(
            [expected],
            Row(
                One(text)
                    .Select(t => new { Like = PostgreSqlRegex.RegexpLike(t, pattern) })
            )
        );
    }

    [Theory]
    [InlineData("a{256}")]
    [InlineData("a{2,1}")]
    [InlineData("a**")]
    [InlineData("a{1}{2}")]
    [InlineData("^*")]
    [InlineData("*a")]
    [InlineData("a)")]
    [InlineData("(a")]
    [InlineData("[a")]
    [InlineData("[b-a]")]
    [InlineData(@"[a-\d]")]
    [InlineData(@"\q")]
    [InlineData(@"\z")]
    [InlineData(@"\p{L}")]
    [InlineData(@"(a)\2")]
    [InlineData("(?<n>a)")]
    [InlineData("(?>a)")]
    [InlineData("a(?i)b")]
    public void FailsOnAPatternThatIsNone(string pattern)
    {
        XunitException thrown = Assert.Throws<XunitException>(() =>
            Substr("a", pattern, 0)
        );
        Assert.Contains(
            "invalid regular expression",
            thrown.Message,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("abc", "x*", "-", "-a-b-c-")]
    [InlineData("abc", "b*", "-", "-a--c-")]
    [InlineData("", "x*", "-", "-")]
    [InlineData("aaa", "^a", "-", "-aa")]
    [InlineData("a b", @"\y", "|", "|a| |b|")]
    [InlineData("aabb", "a|ab", "-", "--b")]
    [InlineData("abc", "(b)", @"[\1\&\\]", @"a[bb\]c")]
    [InlineData("abc", "(b)", "$1$&", "a$1$&c")]
    [InlineData("abc", "(b)", @"\0\n\2", @"a\0\nc")]
    [InlineData("abc", "(x)?b", @"<\1>", "a<>c")]
    [InlineData("abc", "b", @"\", @"a\c")]
    public void ReplacesAsPostgreSqlDoes(
        string text,
        string pattern,
        string replacement,
        string expected
    )
    {
        Assert.Equal(
            [expected],
            Row(
                One(text)
                    .Select(t => new
                    {
                        Replaced = PostgreSqlRegex.RegexpReplace(t, pattern, replacement),
                    })
            )
        );
    }

    private string? Substr(string text, string pattern, int subexpression)
    {
        return (string?)
            Assert.Single(
                Row(
                    One(text)
                        .Select(t => new
                        {
                            Match = PostgreSqlRegex.RegexpSubstr(
                                t,
                                pattern,
                                subexpression
                            ),
                        })
                )
            );
    }

    private static IQueryable<string> One(string text)
    {
        return new[] { text }.AsQueryable();
    }

    private object?[] Row(IQueryable query)
    {
        return Row(new PostgreSqlQuery(query.Expression).TextValue);
    }

    private object?[] Row(string sql)
    {
        return Assert.Single(database.Query(sql).Rows);
    }
}
