using System.Globalization;
using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The functions of PostgreSqlNumeric yield the exact value rounded once to 28 digits:
// those of NumericVectors, computed outside .NET and PostgreSQL, digit by digit.
[Collection(SharedDatabase.Name)]
public sealed class NumericFunctionSemanticsTests(Database database)
{
    private sealed record Row(string Text, decimal X, decimal Y);

    // Round is of the product of the two operands, SqrtRatio of their quotient.
    private static readonly Dictionary<
        string,
        (string Vectors, Expression<Func<ValueTuple<decimal, decimal>, decimal>> Function)
    > Functions = new()
    {
        ["Round"] = (
            NumericVectors.Round,
            v => PostgreSqlNumeric.Round(v.Item1 * v.Item2)
        ),
        ["Divide"] = (
            NumericVectors.Divide,
            v => PostgreSqlNumeric.Divide(v.Item1, v.Item2)
        ),
        ["Sqrt"] = (NumericVectors.Sqrt, v => PostgreSqlNumeric.Sqrt(v.Item1)),
        ["SqrtRatio"] = (
            NumericVectors.SqrtRatio,
            v => PostgreSqlNumeric.Sqrt(v.Item1, v.Item2)
        ),
        ["Exp"] = (NumericVectors.Exp, v => PostgreSqlNumeric.Exp(v.Item1)),
        ["Ln"] = (NumericVectors.Ln, v => PostgreSqlNumeric.Ln(v.Item1)),
        ["Log10"] = (NumericVectors.Log10, v => PostgreSqlNumeric.Log10(v.Item1)),
        ["Log"] = (NumericVectors.Log, v => PostgreSqlNumeric.Log(v.Item1, v.Item2)),
        ["Power"] = (
            NumericVectors.Power,
            v => PostgreSqlNumeric.Power(v.Item1, v.Item2)
        ),
        ["Sin"] = (NumericVectors.Sin, v => PostgreSqlNumeric.Sin(v.Item1)),
        ["Cos"] = (NumericVectors.Cos, v => PostgreSqlNumeric.Cos(v.Item1)),
        ["Tan"] = (NumericVectors.Tan, v => PostgreSqlNumeric.Tan(v.Item1)),
        ["Asin"] = (NumericVectors.Asin, v => PostgreSqlNumeric.Asin(v.Item1)),
        ["Acos"] = (NumericVectors.Acos, v => PostgreSqlNumeric.Acos(v.Item1)),
        ["Atan"] = (NumericVectors.Atan, v => PostgreSqlNumeric.Atan(v.Item1)),
        ["Atan2"] = (
            NumericVectors.Atan2,
            v => PostgreSqlNumeric.Atan2(v.Item1, v.Item2)
        ),
    };

    private static readonly decimal[] Large = [1e28m, 1e27m];

    public static TheoryData<string> Names => [.. Functions.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void YieldsTheExactValueRoundedOnce(string name)
    {
        AssertVectors(name, sql => sql);
    }

    // The second approximation, of 200 places, is tried for so few values that the
    // vectors reach it for some functions only: here the bound of the first one is one
    // that decides nothing.
    [Theory]
    [MemberData(nameof(Names))]
    public void YieldsTheSameValueFromTheSecondApproximationAlone(string name)
    {
        AssertVectors(name, sql => sql.Replace("1e-45", "1e9", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(
        "Round",
        "9999999999999999999999999999",
        "2",
        "Round: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Round",
        "9999999999999999999999999999.5",
        "1",
        "Round: the value has more than 28 digits before its point."
    )]
    [InlineData("Divide", "1", "0", "division by zero")]
    [InlineData(
        "Divide",
        "9999999999999999999999999999",
        "0.5",
        "Divide: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Sqrt",
        "-0.0000000000000000000000000001",
        "0",
        "cannot take square root of a negative number"
    )]
    [InlineData("SqrtRatio", "1", "-3", "cannot take square root of a negative number")]
    [InlineData("SqrtRatio", "1", "0", "division by zero")]
    [InlineData(
        "Exp",
        "64.5",
        "0",
        "Exp: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Exp",
        "9999999999999999999999999999",
        "0",
        "Exp: the value has more than 28 digits before its point."
    )]
    [InlineData("Ln", "0", "0", "cannot take logarithm of zero")]
    [InlineData("Ln", "-1", "0", "cannot take logarithm of a negative number")]
    [InlineData("Log10", "0", "0", "cannot take logarithm of zero")]
    [InlineData("Log", "2", "1", "division by zero")]
    [InlineData("Log", "1", "1", "division by zero")]
    [InlineData("Log", "2", "-2", "cannot take logarithm of a negative number")]
    [InlineData(
        "Log",
        "10",
        "1.0000000000000000000000000001",
        "Log: the value has more than 28 digits before its point."
    )]
    [InlineData("Power", "0", "-1", "division by zero")]
    [InlineData("Power", "0", "-0.5", "cannot take logarithm of zero")]
    [InlineData("Power", "-2", "0.5", "cannot take logarithm of a negative number")]
    [InlineData(
        "Power",
        "10",
        "28",
        "Power: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Power",
        "-3",
        "1001",
        "Power: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Tan",
        "1.5707963267948966192313216916",
        "0",
        "Tan: the value has more than 28 digits before its point."
    )]
    [InlineData(
        "Asin",
        "1.0000000000000000000000000001",
        "0",
        "cannot take square root of a negative number"
    )]
    [InlineData("Acos", "-2", "0", "cannot take square root of a negative number")]
    [InlineData("Atan2", "0", "0", "division by zero")]
    public void FailsWhereNoDecimalIsTheValue(
        string name,
        string x,
        string y,
        string message
    )
    {
        XunitException thrown = Assert.Throws<XunitException>(() =>
            database.Query(Statement(name, [Parsed($"{x} {y} 0"), Parsed("1 1 0")]))
        );

        Assert.Contains(message, thrown.Message, StringComparison.Ordinal);
    }

    // Neither approximation decides a value whose bounds are made useless: it is not
    // guessed.
    [Theory]
    [InlineData("Exp")]
    [InlineData("Ln")]
    [InlineData("Log10")]
    [InlineData("Log")]
    [InlineData("Power")]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    [InlineData("Asin")]
    [InlineData("Acos")]
    [InlineData("Atan")]
    [InlineData("Atan2")]
    public void FailsWhereTheRoundingIsNotDecided(string name)
    {
        string statement = Statement(name, [Parsed("0.5 0.3 0"), Parsed("0.7 0.3 0")])
            .Replace("1e-45", "1e9", StringComparison.Ordinal)
            .Replace("1e-195", "1e9", StringComparison.Ordinal);

        AssertUndecided(name, statement);
    }

    // The product of two decimals may have 57 digits before its point, an angle that
    // takes more places of pi than the statement holds.
    [Fact]
    public void FailsForAnAngleNoDecimalHolds()
    {
        IQueryable<decimal> large = Large.AsQueryable();

        AssertUndecided(
            "Sin",
            new PostgreSqlQuery(
                large.Select(x => PostgreSqlNumeric.Sin(x * x)).Expression
            ).TextValue
        );
        AssertUndecided(
            "Atan2",
            new PostgreSqlQuery(
                large.Select(x => PostgreSqlNumeric.Atan2(1m, x * x)).Expression
            ).TextValue
        );
    }

    private void AssertUndecided(string name, string statement)
    {
        XunitException thrown = Assert.Throws<XunitException>(() =>
            database.Query(statement)
        );

        Assert.Contains(
            $"{name}: 200 decimal places do not decide how the value is rounded.",
            thrown.Message,
            StringComparison.Ordinal
        );
    }

    private void AssertVectors(string name, Func<string, string> changed)
    {
        Row[] rows =
        [
            .. Functions[name]
                .Vectors.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(Parsed),
        ];
        Assert.NotEmpty(rows);

        ResultSet result = database.Query(changed(Statement(name, rows)));

        Assert.Equal(
            rows.Select(row => row.Text),
            result.Rows.Select(row =>
                Described(row[0]!)
                + (
                    rows[0].Text.Count(char.IsWhiteSpace) == 1
                        ? ""
                        : " " + Described(row[1]!)
                )
                + " "
                + Convert.ToString(row[2], CultureInfo.InvariantCulture)
            )
        );
    }

    private static string Statement(string name, Row[] rows)
    {
        Expression<Func<ValueTuple<decimal, decimal>, decimal>> function = Functions[
            name
        ].Function;
        // The tuples of the vectors and the value of the function for each, in order.
        ParameterExpression row = function.Parameters[0];
        IQueryable<(decimal, decimal)> source = rows.Select(vector =>
                (vector.X, vector.Y)
            )
            .ToArray()
            .AsQueryable();
        Expression<
            Func<ValueTuple<decimal, decimal>, ValueTuple<decimal, decimal, decimal>>
        > selector = Expression.Lambda<
            Func<ValueTuple<decimal, decimal>, ValueTuple<decimal, decimal, decimal>>
        >(
            Expression.New(
                typeof(ValueTuple<decimal, decimal, decimal>).GetConstructor([
                    typeof(decimal),
                    typeof(decimal),
                    typeof(decimal),
                ])!,
                Expression.Field(row, "Item1"),
                Expression.Field(row, "Item2"),
                function.Body
            ),
            row
        );
        return new PostgreSqlQuery(source.Select(selector).Expression).TextValue;
    }

    private static Row Parsed(string text)
    {
        string[] parts = text.Trim().Split(' ');
        return new Row(
            text.Trim(),
            decimal.Parse(parts[0], CultureInfo.InvariantCulture),
            parts.Length == 2 ? 0m : decimal.Parse(parts[1], CultureInfo.InvariantCulture)
        );
    }

    private static string Described(object value)
    {
        return Convert.ToString(value, CultureInfo.InvariantCulture)!;
    }
}
