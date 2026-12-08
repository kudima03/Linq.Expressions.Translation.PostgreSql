namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// A double precision number as the numeric of its exact value. The cast of
// PostgreSQL keeps its first 15 significant digits; the number itself is a whole
// mantissa of 53 bits times a power of two, which a numeric holds digit by digit.
// The 64 bits are read from the bytes float8send writes: the sign, the 11 bits of
// the exponent and the 52 of the mantissa, which has one more bit above them unless
// the exponent is 0. The mantissa is multiplied by the power of two, or divided by
// it at the scale where the quotient ends. NaN and the infinities, whose exponent
// has all its bits, are no number of a decimal: they fail, as .NET does.
// Named, the number is written once, as the bits b of a one-row subquery u, and its
// mantissa m and exponent e as the columns of another, w; otherwise it is written
// wherever its bits are read, as SqlFitted writes its value twice.
internal sealed class SqlExact(
    SqlExpression value,
    SqlExpression failure,
    bool named,
    Type type
) : SqlExpression(type)
{
    // The exponent of NaN and of the infinities: 2047 - 1075.
    private const int Unbounded = 972;

    public override IEnumerable<SqlExpression> Operands => [value];

    public override bool Nullable => value.Nullable;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        string bits = writer
            .Part()
            .Append("CAST(CAST('x' || ENCODE(FLOAT8SEND(")
            .Render(value, SqlMode.Value)
            .Append("), 'hex') AS bit(64)) AS bigint)")
            .ToString();
        string outside = writer.Part().Render(failure, SqlMode.Value).ToString();
        _ = writer.Append(
            named
                ? $"(SELECT {Number("w.m", "w.e", outside)} FROM (SELECT "
                    + $"{Mantissa("u.b")} AS m, {Exponent("u.b")} AS e "
                    + $"FROM (SELECT {bits} AS b OFFSET 0) AS u) AS w)"
                : Number(Mantissa(bits), Exponent(bits), outside)
        );
    }

    // The mantissa with its sign: the low 52 bits and the bit above them.
    private static string Mantissa(string bits)
    {
        return $"(1 - (2 * (({bits} >> 63) & 1))) * (({bits} & 4503599627370495) + "
            + $"(LEAST(({bits} >> 52) & 2047, 1) * 4503599627370496))";
    }

    // The power of two the mantissa is multiplied by.
    private static string Exponent(string bits)
    {
        return $"CAST(GREATEST(({bits} >> 52) & 2047, 1) - 1075 AS integer)";
    }

    private static string Number(string mantissa, string exponent, string outside)
    {
        const string two = "POWER(CAST(2 AS numeric), GREATEST(";
        return $"CASE WHEN {exponent} = {Unbounded} THEN {outside} ELSE "
            + $"ROUND({mantissa} * {two}{exponent}, 0)), GREATEST(-{exponent}, 0)) / "
            + $"{two}-{exponent}, 0)) END";
    }
}
