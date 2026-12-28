using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// System.Decimal against numeric. A decimal holds 96 bits of digits and up to 28
// decimal places; a numeric has no such limit, so its sums, differences and
// products are exact where a decimal rounds or overflows, and they are left exact in
// the statement; a client reads them as a decimal (Legible).
// A quotient is not exact in either: numeric cuts it at a scale of its own, about
// 16 significant digits or the scale of the operands, where a decimal keeps as many
// decimal places as its 96 bits hold. A quotient and an average are therefore
// computed to 30 places and rounded to the places of a decimal (SqlFitted).
internal sealed partial class Translator
{
    // The places a quotient is computed to, past the 28 of a decimal.
    private const int QuotientScale = 30;

    // The keys of GROUP BY that are not columns.
    private readonly HashSet<SqlExpression> _keys = [];

    private static bool IsDecimal(Type type)
    {
        return ScalarTypes.Underlying(type) == typeof(decimal);
    }

    // left / right of decimals: the dividend padded to 30 places, which is then the
    // scale of the quotient.
    private SqlFitted Quotient(SqlExpression left, SqlExpression right, Type type)
    {
        return Fitted(
            new SqlBinary(
                "/",
                SqlBinaryKind.Arithmetic,
                Padded(left),
                right,
                type,
                left.Nullable || right.Nullable
            )
        );
    }

    // A sum, a difference or a product of a decimal that has the places of one has
    // more places or digits than a decimal holds, which rounds it and which no
    // client reads: it is fitted as a quotient is. Of other decimals it is exact.
    private static bool IsInexact(SqlBinary operation)
    {
        return operation.Symbol is "+" or "-" or "*" && operation.Places.Fitted;
    }

    // A decimal as a client reads it, which fails on a numeric of more places than a
    // System.Decimal holds, though they be zeros. The statement computes with a
    // product and with the zeros a rounded value is padded with as they are, so that
    // a value is fitted, or its zeros trimmed, only where it leaves the statement.
    private SqlExpression Legible(SqlExpression value)
    {
        return IsLegible(value) ? value
            : value.Places.Count > SqlPlaces.Most ? Fitted(value)
            : new SqlFunction("TRIM_SCALE", [value], value.Type, value.Nullable);
    }

    private static bool IsLegible(SqlExpression value)
    {
        return !IsDecimal(value.Type)
            || value.Places is { Count: <= SqlPlaces.Most, Padded: false };
    }

    private static readonly double Tenth = 0.1;

    // Whether the runtime converts a double or a float to the decimal nearest to its
    // exact value, as .NET 11 does: 0.1000000000000000055511151231 for 0.1. An
    // earlier one rounds it to 15 significant digits first, or to 7, as the cast of
    // PostgreSQL does (a real to 6).
    private static readonly bool IsExact = (decimal)Tenth != 0.1m;

    // (decimal)x of a floating-point number where the conversion is exact: the
    // exact value, rounded to the places of a decimal. It reads the bits of the
    // number several times, so it names the number as a fitted value is named.
    private SqlFitted Precise(SqlExpression value, Type type)
    {
        bool named = IsNamed(value);
        SqlCast failure = Failure(
            "Value was either too large or too small for a Decimal.",
            "numeric",
            type
        );
        return new SqlFitted(new SqlExact(value, failure, named, type), named);
    }

    private static SqlFunction Padded(SqlExpression value)
    {
        return new SqlFunction(
            "ROUND",
            [value, Integer(QuotientScale)],
            value.Type,
            value.Nullable
        );
    }

    // A value rounded to the places of a decimal, which reads it twice. A value of
    // the row is named in a subquery and written once, so that a quotient of a
    // quotient grows by a constant. A subquery cannot name what its SELECT computes
    // of its rows: an aggregate without a column and a window function written in
    // it are its own, over its one row, and PostgreSQL finds no key of GROUP BY in
    // it but a column. Such a value is written twice.
    private SqlFitted Fitted(SqlExpression value)
    {
        return new SqlFitted(value, IsNamed(value));
    }

    private bool IsNamed(SqlExpression value)
    {
        return !value.Any(part =>
            part.IsAggregate || part.IsWindow || _keys.Contains(part)
        );
    }
}
