using System.Globalization;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

public sealed record ParseSemanticsTests
{
    [Fact]
    public void ParsesTextAsLong()
    {
        Expression query = Orders
            .Select(o =>
                long.Parse(o.Number, NumberStyles.Integer, CultureInfo.InvariantCulture)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsDecimal()
    {
        Expression query = Orders
            .Select(o =>
                decimal.Parse(o.Number, NumberStyles.Float, CultureInfo.InvariantCulture)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?\s*$)', '?') AS numeric) AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsBoolean()
    {
        Expression query = Orders.Select(o => bool.Parse(o.Number)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*(true|false)\s*$)', '?', 'i') AS boolean)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsDateOnly()
    {
        Expression query = Orders
            .Select(o => DateOnly.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TO_DATE(t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}\s*$' THEN 'YYYY-MM-DD' ELSE 'MM/DD/YYYY' END)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsTimeOnly()
    {
        Expression query = Orders
            .Select(o => TimeOnly.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(t0."Number" AS time)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsUniversalDateTime()
    {
        Expression query = Orders
            .Select(o =>
                DateTime.Parse(
                    o.Number,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TO_TIMESTAMP('+00 ' || t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}([T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]{1,6})?)?)?\s*$' THEN 'TZH YYYY-MM-DD"T"HH24:MI:SS.US' ELSE 'TZH MM/DD/YYYY HH24:MI:SS.US' END)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // Without a zone in the text, AdjustToUniversal alone converts nothing.
    [Theory]
    [InlineData(DateTimeStyles.None)]
    [InlineData(DateTimeStyles.AdjustToUniversal)]
    [InlineData(DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind)]
    public void ParsesTextAsUnspecifiedDateTime(DateTimeStyles styles)
    {
        Expression query = Orders
            .Select(o => DateTime.Parse(o.Number, CultureInfo.InvariantCulture, styles))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TO_TIMESTAMP('+00 ' || t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}([T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]{1,6})?)?)?\s*$' THEN 'TZH YYYY-MM-DD"T"HH24:MI:SS.US' ELSE 'TZH MM/DD/YYYY HH24:MI:SS.US' END) AT TIME ZONE 'UTC'
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByUniversalDateTime()
    {
        Expression query = Orders
            .Where(o =>
                DateTime.Parse(
                    o.Number,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
                ) > new DateTime(2024, 1, 2, 10, 30, 0, DateTimeKind.Utc)
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE (TO_TIMESTAMP('+00 ' || t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}([T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]{1,6})?)?)?\s*$' THEN 'TZH YYYY-MM-DD"T"HH24:MI:SS.US' ELSE 'TZH MM/DD/YYYY HH24:MI:SS.US' END) AT TIME ZONE 'UTC') > TIMESTAMP '2024-01-02 10:30:00'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The local zone of the client, which these styles read or convert through, is
    // not known to the server.
    [Theory]
    [InlineData(DateTimeStyles.AssumeUniversal)]
    [InlineData(DateTimeStyles.AssumeLocal)]
    [InlineData(DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal)]
    public void RejectsParsingDateTimeThroughLocalZone(DateTimeStyles styles)
    {
        Expression query = Orders
            .Select(o => DateTime.Parse(o.Number, CultureInfo.InvariantCulture, styles))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(styles.ToString(), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParsesTextAsGuid()
    {
        Expression query = Orders.Select(o => Guid.Parse(o.Number)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(t0."Number" AS uuid)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesEmptyTextAsNull()
    {
        Expression query = Orders
            .Select(o =>
                string.IsNullOrEmpty(o.Note)
                    ? (long?)null
                    : long.Parse(
                        o.Note,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture
                    )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Note" IS NULL) OR (t0."Note" = '') THEN NULL ELSE CAST(REGEXP_REPLACE(t0."Note", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByParsedLong()
    {
        Expression query = Orders
            .Where(o =>
                long.Parse(o.Number, NumberStyles.Integer, CultureInfo.InvariantCulture)
                > 100
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint) > 100
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByParsedDateTime()
    {
        Expression query = Orders
            .Where(o =>
                DateTime.Parse(o.Number, CultureInfo.InvariantCulture)
                > new DateTime(2024, 1, 2, 10, 30, 0)
            )
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE (TO_TIMESTAMP('+00 ' || t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}([T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]{1,6})?)?)?\s*$' THEN 'TZH YYYY-MM-DD"T"HH24:MI:SS.US' ELSE 'TZH MM/DD/YYYY HH24:MI:SS.US' END) AT TIME ZONE 'UTC') > TIMESTAMP '2024-01-02 10:30:00'
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesParsedGuidWithColumn()
    {
        Expression query = Orders
            .Where(o => Guid.Parse(o.Number) == o.TrackingId)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CAST(t0."Number" AS uuid) = t0."TrackingId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsInteger()
    {
        Expression query = Orders
            .Select(o =>
                int.Parse(o.Number, NumberStyles.Integer, CultureInfo.InvariantCulture)
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS integer)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsDouble()
    {
        Expression query = Orders
            .Select(o => double.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?(([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?|nan|infinity)\s*$)', '?', 'i') AS double precision)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsDateTimeWithoutStyles()
    {
        Expression query = Orders
            .Select(o => DateTime.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT TO_TIMESTAMP('+00 ' || t0."Number", CASE WHEN t0."Number" ~ '^\s*[0-9]{4}[-/.][0-9]{1,2}[-/.][0-9]{1,2}([T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]{1,6})?)?)?\s*$' THEN 'TZH YYYY-MM-DD"T"HH24:MI:SS.US' ELSE 'TZH MM/DD/YYYY HH24:MI:SS.US' END) AT TIME ZONE 'UTC'
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesTextAsGuidWithProvider()
    {
        Expression query = Orders
            .Select(o => Guid.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(t0."Number" AS uuid)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsParsingWithCurrentCulture()
    {
        Expression query = Orders.Select(o => long.Parse(o.Number)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingDateWithCurrentCulture()
    {
        Expression query = Orders.Select(o => DateOnly.Parse(o.Number)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithSpecificCulture()
    {
        Expression query = Orders
            .Select(o =>
                long.Parse(
                    o.Number,
                    NumberStyles.Integer,
                    CultureInfo.GetCultureInfo("de-DE")
                )
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithComputedCulture()
    {
        Expression query = Orders
            .Select(o =>
                long.Parse(
                    o.Number,
                    NumberStyles.Integer,
                    o.IsPaid ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture
                )
            )
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithCopyOfInvariantCultureWithOtherDecimalSeparator()
    {
        CultureInfo comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        Expression query = Orders.Select(o => double.Parse(o.Number, comma)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithCopyOfInvariantCultureWithOtherNegativeSign()
    {
        CultureInfo tilde = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        tilde.NumberFormat.NegativeSign = "~";
        Expression query = Orders.Select(o => int.Parse(o.Number, tilde)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithCopyOfInvariantCultureWithOtherShortDatePattern()
    {
        CultureInfo dayFirst = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        dayFirst.DateTimeFormat.ShortDatePattern = "dd/MM/yyyy";
        Expression query = Orders
            .Select(o => DateOnly.Parse(o.Number, dayFirst))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithUnmodifiedCopyOfInvariantCulture()
    {
        CultureInfo copy = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        Expression query = Orders.Select(o => double.Parse(o.Number, copy)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsParsingWithCultureOfEmptyName()
    {
        CultureInfo empty = new CultureInfo("");
        Expression query = Orders.Select(o => double.Parse(o.Number, empty)).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParsesWithInvariantCultureHeldInVariable()
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        Expression query = Orders
            .Select(o => double.Parse(o.Number, invariant))
            .Expression;

        Assert.Equal(
            new PostgreSqlQuery(
                Orders
                    .Select(o => double.Parse(o.Number, CultureInfo.InvariantCulture))
                    .Expression
            ).TextValue,
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RejectsParsingIntoDuration()
    {
        Expression query = Orders
            .Select(o => TimeSpan.Parse(o.Number, CultureInfo.InvariantCulture))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("Parse", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NumberStyles.Number)]
    [InlineData(NumberStyles.Currency)]
    [InlineData(NumberStyles.Any)]
    public void ParsesTextAsIntegerWithStyleAllowingSignedDecimal(NumberStyles styles)
    {
        Expression query = Orders
            .Select(o => int.Parse(o.Number, styles, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS integer)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A cast reads a decimal number: hexadecimal or binary digits would be read as
    // another number.
    [Theory]
    [InlineData(NumberStyles.HexNumber)]
    [InlineData(NumberStyles.AllowHexSpecifier)]
    [InlineData(NumberStyles.BinaryNumber)]
    [InlineData(NumberStyles.AllowBinarySpecifier)]
    public void RejectsParsingHexadecimalOrBinaryText(NumberStyles styles)
    {
        Expression query = Orders
            .Select(o => long.Parse(o.Number, styles, CultureInfo.InvariantCulture))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(styles.ToString(), exception.Message, StringComparison.Ordinal);
    }

    // A cast accepts a sign and surrounding white space, which the parse would reject.
    [Theory]
    [InlineData(NumberStyles.None)]
    [InlineData(NumberStyles.AllowLeadingSign)]
    [InlineData(NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite)]
    [InlineData(NumberStyles.AllowTrailingSign | NumberStyles.AllowParentheses)]
    [InlineData(NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint)]
    public void RejectsParsingWithoutSignOrWhiteSpace(NumberStyles styles)
    {
        Expression query = Orders
            .Select(o => decimal.Parse(o.Number, styles, CultureInfo.InvariantCulture))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(styles.ToString(), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParsesDecimalWithoutPointStrictly()
    {
        Expression query = Orders
            .Select(o =>
                decimal.Parse(
                    o.Number,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture
                )
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT CAST(REGEXP_REPLACE(t0."Number", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS numeric) AS q OFFSET 0) AS v)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ParsesNullableTextStrictly()
    {
        Expression query = Orders
            .Select(o => long.Parse(o.Note!, CultureInfo.InvariantCulture))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(REGEXP_REPLACE(t0."Note", '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
