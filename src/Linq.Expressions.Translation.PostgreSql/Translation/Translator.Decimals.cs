using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// System.Decimal against numeric. A decimal holds 96 bits of digits and up to 28
// decimal places; a numeric has no such limit, so its sums, differences and
// products are exact where a decimal rounds or overflows, and they are left exact.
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
        return operation.Symbol is "+" or "-" or "*"
            && (operation.Left.IsFitted || operation.Right.IsFitted);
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
        return new SqlFitted(
            value,
            !value.Any(part => part.IsAggregate || part.IsWindow || _keys.Contains(part))
        );
    }
}
