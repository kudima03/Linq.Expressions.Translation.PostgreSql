using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Markers;

// PostgreSqlCollation.C marks COLLATE "C", the order of code points, wherever a
// string comparer is taken and as C.Compare(a, b) compared with 0. It is the
// collation alone: no key of the text, which StringComparer.Ordinal needs for the
// order of UTF-16 code units (#160).
public sealed record CollationTests
{
    public static TheoryData<Expression<Func<Customer, bool>>, string> NonNullable =>
        new()
        {
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") < 0,
                "t0.\"Name\" COLLATE \"C\" < 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") <= 0,
                "t0.\"Name\" COLLATE \"C\" <= 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") > 0,
                "t0.\"Name\" COLLATE \"C\" > 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") >= 0,
                "t0.\"Name\" COLLATE \"C\" >= 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") == 0,
                "t0.\"Name\" COLLATE \"C\" = 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Name, "C") != 0,
                "t0.\"Name\" COLLATE \"C\" <> 'C'"
            },
        };

    // The comparer ranks null below every string, so "less than" keeps the null rows.
    public static TheoryData<Expression<Func<Customer, bool>>, string> NullableColumn =>
        new()
        {
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") < 0,
                "(t0.\"Email\" IS NULL) OR (t0.\"Email\" COLLATE \"C\" < 'C')"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") <= 0,
                "(t0.\"Email\" IS NULL) OR (t0.\"Email\" COLLATE \"C\" <= 'C')"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") > 0,
                "t0.\"Email\" COLLATE \"C\" > 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") >= 0,
                "t0.\"Email\" COLLATE \"C\" >= 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") == 0,
                "t0.\"Email\" COLLATE \"C\" IS NOT DISTINCT FROM 'C'"
            },
            {
                c => PostgreSqlCollation.C.Compare(c.Email, "C") != 0,
                "t0.\"Email\" COLLATE \"C\" IS DISTINCT FROM 'C'"
            },
        };

    [Theory]
    [MemberData(nameof(NonNullable))]
    [MemberData(nameof(NullableColumn))]
    public void ComparesByCodePoints(
        Expression<Func<Customer, bool>> predicate,
        string condition
    )
    {
        Expression query = Customers.Where(predicate).Select(c => c.Id).Expression;

        Assert.Equal(
            Sql.Valid(
                $"""
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE {condition}
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersByCodePoints()
    {
        Expression query = Customers
            .OrderBy(c => c.Name, PostgreSqlCollation.C)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                ORDER BY t0."Name" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersDescendingByCodePoints()
    {
        Expression query = Customers
            .OrderByDescending(c => c.Name, PostgreSqlCollation.C)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                ORDER BY t0."Name" COLLATE "C" DESC
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void AddsThenByKeyInCodePointOrder()
    {
        Expression query = Customers
            .OrderBy(c => c.Id)
            .ThenBy(c => c.Name, PostgreSqlCollation.C)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                ORDER BY t0."Id", t0."Name" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Nulls come first ascending and last descending, as for every .NET comparer.
    [Fact]
    public void PutsNullsLastWhenOrderingNullableColumnDescendingByCodePoints()
    {
        Expression query = Customers
            .OrderBy(c => c.Id)
            .ThenByDescending(c => c.Email, PostgreSqlCollation.C)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                ORDER BY t0."Id", t0."Email" COLLATE "C" DESC NULLS LAST
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersValuesByCodePoints()
    {
        Expression query = Customers
            .Select(c => c.Name)
            .Order(PostgreSqlCollation.C)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Name"
                FROM "Customer" AS t0
                ORDER BY t0."Name" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersNullableValuesDescendingByCodePoints()
    {
        Expression query = Customers
            .Select(c => c.Email)
            .OrderDescending(PostgreSqlCollation.C)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Email"
                FROM "Customer" AS t0
                ORDER BY t0."Email" COLLATE "C" DESC NULLS LAST
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // MIN and MAX in the "C" collation are read in the collation of the database.
    [Fact]
    public void ReadsMinimumOfTableByCodePoints()
    {
        Expression query = Orders
            .Select(o => o.Note)
            .Executed(q => q.Min(PostgreSqlCollation.C));

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MIN(t0."Note" COLLATE "C") COLLATE "default"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsMaximumByCodePointsWithCapturedComparer()
    {
        IComparer<string?> comparer = PostgreSqlCollation.C;
        Expression query = Orders.Select(o => o.Number).Executed(q => q.Max(comparer));

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MAX(t0."Number" COLLATE "C") COLLATE "default"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsMaximumOfFilteredGroupByCodePoints()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                g.Where(o => o.IsPaid).Select(o => o.Number).Max(PostgreSqlCollation.C)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MAX(t0."Number" COLLATE "C") FILTER (WHERE t0."IsPaid") COLLATE "default"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsMinimumOfSubqueryByCodePoints()
    {
        Expression query = Customers
            .Select(c =>
                Orders
                    .Where(o => o.CustomerId == c.Id)
                    .Select(o => o.Number)
                    .Min(PostgreSqlCollation.C)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT MIN(t1."Number" COLLATE "C") COLLATE "default" FROM "Order" AS t1 WHERE t1."CustomerId" = t0."Id")
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesElementOfLeastKeyByCodePoints()
    {
        Expression query = Customers.Executed(q =>
            q.MinBy(c => c.Name, PostgreSqlCollation.C)
        );

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id",
                t0."Name",
                t0."Email",
                t0."Region",
                t0."IsActive"
                FROM "Customer" AS t0
                ORDER BY t0."Name" COLLATE "C"
                LIMIT 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesElementOfGreatestKeyByCodePoints()
    {
        Expression query = Customers.Executed(q =>
            q.MaxBy(c => c.Name, PostgreSqlCollation.C)
        );

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id",
                t0."Name",
                t0."Email",
                t0."Region",
                t0."IsActive"
                FROM "Customer" AS t0
                ORDER BY t0."Name" COLLATE "C" DESC
                LIMIT 1
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesLeastOfArrayByCodePoints()
    {
        Expression query = Orders
            .Select(o => new[] { o.Number, o.Note, "m" }.Min(PostgreSqlCollation.C))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LEAST(t0."Number" COLLATE "C", t0."Note" COLLATE "C", 'm' COLLATE "C") COLLATE "default"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesGreatestOfArrayWithNullByCodePoints()
    {
        Expression query = Orders
            .Select(o => new[] { o.Note, null }.Max(PostgreSqlCollation.C))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT GREATEST(t0."Note" COLLATE "C", NULL COLLATE "C") COLLATE "default"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersWindowByCodePoints()
    {
        Expression query = Trees
            .Over(
                Customers,
                null,
                rows =>
                    rows.OrderBy(c => c.Region)
                        .ThenByDescending(c => c.Name, PostgreSqlCollation.C),
                null,
                (c, w) => w.RowNumber()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT ROW_NUMBER() OVER (ORDER BY t0."Region", t0."Name" COLLATE "C" DESC)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void OrdersWindowOfValuesByCodePoints()
    {
        Expression query = Trees
            .Over(
                Customers.Select(c => c.Name),
                null,
                rows => rows.Order(PostgreSqlCollation.C),
                null,
                (n, w) => w.Rank()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT RANK() OVER (ORDER BY t0."Name" COLLATE "C")
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsFirstOfGroupOrderedByCodePoints()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                g.OrderBy(o => o.Note, PostgreSqlCollation.C)
                    .ThenByDescending(o => o.Id)
                    .Select(o => o.Id)
                    .First()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (ARRAY_AGG(t0."Id" ORDER BY t0."Note" COLLATE "C" NULLS FIRST, t0."Id" DESC))[1]
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsGroupOrderedByCodePoints()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                string.Join(
                    "",
                    g.OrderBy(o => o.Note, PostgreSqlCollation.C).Select(o => o.Number)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(STRING_AGG(t0."Number", '' ORDER BY t0."Note" COLLATE "C" NULLS FIRST), '')
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The distinct values sorted by themselves are joined in the "C" collation, and the text is read in the collation of the database.
    [Fact]
    public void JoinsDistinctValuesOfGroupInCodePointOrder()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                string.Join(
                    ",",
                    g.Select(o => o.Number)
                        .Distinct()
                        .OrderBy(n => n, PostgreSqlCollation.C)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(STRING_AGG(DISTINCT t0."Number" COLLATE "C", ',' ORDER BY t0."Number" COLLATE "C"), '') COLLATE "default"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsDistinctValuesOfGroupInDescendingCodePointOrder()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
                string.Join(
                    ",",
                    g.Select(o => o.Number)
                        .Distinct()
                        .OrderByDescending(n => n, PostgreSqlCollation.C)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(STRING_AGG(DISTINCT t0."Number" COLLATE "C", ',' ORDER BY t0."Number" COLLATE "C" DESC), '') COLLATE "default"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // #182: the separator is an argument of STRING_AGG beside the collated values;
    // with a collation of its own it is collated too.
    [Fact]
    public void JoinsDistinctValuesOfGroupWithDecodedSeparatorInCodePointOrder()
    {
        Expression query = Attachments
            .GroupBy(a => a.Content)
            .Select(g =>
                string.Join(
                    Encoding.UTF8.GetString(g.Key),
                    g.Select(a => a.Name)
                        .Distinct()
                        .OrderBy(n => n, PostgreSqlCollation.C)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(STRING_AGG(DISTINCT t0."Name" COLLATE "C", CONVERT_FROM(t0."Content", 'UTF8') COLLATE "default" COLLATE "C" ORDER BY t0."Name" COLLATE "C"), '') COLLATE "default"
                FROM "Attachment" AS t0
                GROUP BY t0."Content"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void JoinsSubqueryOrderedByCodePoints()
    {
        Expression query = Customers
            .Select(c =>
                string.Join(
                    ",",
                    Orders
                        .Where(o => o.CustomerId == c.Id)
                        .Select(o => o.Number)
                        .OrderBy(n => n, PostgreSqlCollation.C)
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT COALESCE(STRING_AGG(t1."Number", ',' ORDER BY t1."Number" COLLATE "C"), '') FROM "Order" AS t1 WHERE t1."CustomerId" = t0."Id")
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesTwoColumnsByCodePoints()
    {
        Expression query = Customers
            .Where(c => PostgreSqlCollation.C.Compare(c.Name, c.Region) > 0)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Name" COLLATE "C" > t0."Region"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // #182: an extreme in the "C" collation is given the collation of the database
    // back explicitly, which PostgreSQL does not let meet the explicit "C" of the
    // other side: on the right of a comparison it is collated too.
    [Fact]
    public void ComparesWithTheLeastOfAGroupOnTheRightByCodePoints()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Where(g =>
                PostgreSqlCollation.C.Compare(
                    "B",
                    g.Select(o => o.Number).Min(PostgreSqlCollation.C)
                ) < 0
            )
            .Select(g => g.Key)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                HAVING 'B' COLLATE "C" < MIN(t0."Number" COLLATE "C") COLLATE "default" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void EquatesWithTheGreatestOfAnArrayOnTheRightByCodePoints()
    {
        Expression query = Orders
            .Where(o =>
                PostgreSqlCollation.C.Compare(
                    o.Number,
                    new[] { o.Note, "C" }.Max(PostgreSqlCollation.C)
                ) == 0
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE t0."Number" COLLATE "C" = GREATEST(t0."Note" COLLATE "C", 'C' COLLATE "C") COLLATE "default" COLLATE "C"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A code point above U+FFFF is after U+E000..U+FFFF in the "C" collation: the text needs no key, where StringComparer.Ordinal has one.
    [Fact]
    public void ComparesWithAConstantAboveTheBasicPlaneAsItIs()
    {
        IComparer<string?> comparer = PostgreSqlCollation.C;
        Expression query = Customers
            .Where(c => comparer.Compare(c.Name, "\U0001F600") > 0)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                WHERE t0."Name" COLLATE "C" > '😀'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void SelectsComparisonOfNullableColumnAsValue()
    {
        Expression query = Customers
            .Select(c => PostgreSqlCollation.C.Compare(c.Email, "C") > 0)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(t0."Email" COLLATE "C" > 'C', FALSE)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsComparisonWithOtherThanZero()
    {
        Expression query = Customers
            .Where(c => PostgreSqlCollation.C.Compare(c.Name, "C") > 1)
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Compare", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsReversedComparison()
    {
        Expression query = Customers
            .Where(c => 0 < PostgreSqlCollation.C.Compare(c.Name, "C"))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Compare", exception.Message, StringComparison.Ordinal);
    }

    // Compare of another comparer, StringComparer.Ordinal among them, is no marker.
    [Fact]
    public void RejectsCompareOfAnotherComparer()
    {
        Expression query = Customers
            .Where(c => StringComparer.Ordinal.Compare(c.Name, "C") > 0)
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Compare", exception.Message, StringComparison.Ordinal);
    }

    // An equality comparer asks for no order: it is rejected, the ordinal one too.
    [Fact]
    public void RejectsAnEqualityComparer()
    {
        Expression query = Customers
            .Select(c => c.Name)
            .Distinct(StringComparer.Ordinal)
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Distinct", exception.Message, StringComparison.Ordinal);
    }

    // The comparer is one of its own: in memory it orders as COLLATE "C" does, by
    // code points, a null below every string. It differs from the ordinal order
    // only where a character above U+FFFF meets one of U+E000..U+FFFF.
    [Theory]
    [InlineData("a", "b", -1, -1)]
    [InlineData("b", "a", 1, 1)]
    [InlineData("a", "a", 0, 0)]
    [InlineData("", "a", -1, -1)]
    [InlineData("a", "ab", -1, -1)]
    [InlineData("ab", "a", 1, 1)]
    [InlineData("ab", "b", -1, -1)]
    [InlineData("a", "a\0", -1, -1)]
    [InlineData("a\0", "a", 1, 1)]
    [InlineData("\uFFFD", "\U0001F600", -1, 1)]
    [InlineData("\U0001F600", "\uE000", 1, -1)]
    [InlineData("a\U0001F600", "a\uFFFD", 1, -1)]
    [InlineData("\U0001F600", "\U0001F601", -1, -1)]
    [InlineData(null, "", -1, -1)]
    [InlineData("", null, 1, 1)]
    [InlineData(null, null, 0, 0)]
    public void ComparesInMemoryByCodePoints(
        string? left,
        string? right,
        int expected,
        int ordinal
    )
    {
        Assert.Equal(expected, Math.Sign(PostgreSqlCollation.C.Compare(left, right)));
        Assert.Equal(ordinal, Math.Sign(string.CompareOrdinal(left, right)));
    }
}
