using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// NaN in .NET against PostgreSQL. PostgreSQL takes NaN for equal to itself and
// greater than every number, so that it can be sorted and indexed; in .NET the
// operators ==, <, <=, > and >= are false for it and != is true, while a sort, Min,
// Max, MinBy and MaxBy rank it below every number (Comparer<double>) and Equals,
// Distinct, GroupBy, Join and Contains take it for equal to itself, as PostgreSQL
// does. So a comparison of floating-point values that PostgreSQL would decide by
// NaN being the greatest is guarded, the keys of an order put NaN first, and Max
// and Min are taken of the negated values. Math.Max and Math.Min are NaN when one of
// their values is, where LEAST ignores it, and tell the zeros apart, which
// PostgreSQL takes for equal.
internal sealed partial class Translator
{
    // The text PostgreSQL reads NaN from, of the type of what it is compared with.
    private static readonly SqlFragment NaN = new("'NaN'", typeof(double));

    // Whether a value may be NaN: a floating-point one that is no other constant,
    // no number converted from an integer or a decimal, and no rank or distribution
    // of a window.
    private static bool MayBeNaN(SqlExpression value)
    {
        return IsFloating(value.Type)
            && value switch
            {
                SqlConstant { Value: double number } => double.IsNaN(number),
                SqlConstant { Value: float number } => float.IsNaN(number),
                SqlCast conversion => IsFloating(conversion.Operand.Type),
                SqlWindowFunction function => function.IsRead,
                SqlRequired required => MayBeNaN(required.Operand),
                _ => true,
            };
    }

    // left < right and the like, false where PostgreSQL finds NaN the greater: on
    // the left of > and >=, on the right of < and <=.
    private static SqlExpression Ordered(SqlBinary comparison)
    {
        SqlExpression greater = comparison.Symbol is ">" or ">="
            ? comparison.Left
            : comparison.Right;
        return MayBeNaN(greater)
            ? Logical("AND", comparison, Compare("<>", greater, NaN))
            : comparison;
    }

    // left = right, false for NaN on both sides, and left <> right, true for it. A
    // constant other than NaN on either side already decides it so.
    private static SqlExpression Unequal(
        SqlExpression comparison,
        SqlExpression left,
        SqlExpression right,
        bool negated
    )
    {
        return !MayBeNaN(left) || !MayBeNaN(right) ? comparison
            : left.Nullable
                ? Logical(
                    negated ? "OR" : "AND",
                    comparison,
                    Distinct(left, NaN, !negated)
                )
            : negated ? Logical("OR", comparison, Compare("=", left, NaN))
            : Logical("AND", comparison, Compare("<>", left, NaN));
    }

    // The keys that sort a value as .NET does. NaN comes before every number
    // ascending and after them descending: a value that is never NULL is sorted as
    // NULL where it is NaN, and one that may be NULL by whether it is NaN first, its
    // nulls first ascending and last descending as elsewhere, or last when asked.
    private static IEnumerable<Ordering> Keys(
        SqlExpression value,
        bool descending,
        bool nullsLast
    )
    {
        return !MayBeNaN(value) ? [new Ordering(value, descending, nullsLast)]
            : !value.Nullable
                ?
                [
                    new Ordering(
                        new SqlFunction("NULLIF", [value, NaN], value.Type, true),
                        descending,
                        descending
                    ),
                ]
            :
            [
                new Ordering(
                    new SqlBinary(
                        "=",
                        SqlBinaryKind.Arithmetic,
                        value,
                        NaN,
                        typeof(bool?),
                        true
                    ),
                    !descending,
                    nullsLast
                ),
                new Ordering(value, descending, nullsLast),
            ];
    }

    // Max of floating-point values is NaN only when every value is, and Min is NaN
    // when one of them is, the reverse of MAX and MIN: -MIN(-x) and -MAX(-x).
    private static SqlUnary Negated(SqlExpression value)
    {
        return new SqlUnary("-", value, value.Type);
    }

    // Math.Max and Math.Min of two floating-point values. GREATEST is NaN when one
    // of them is, as Math.Max is; LEAST would then be the other one, so Math.Min is
    // the greatest of the negated values, negated. Of the two zeros, which
    // PostgreSQL takes for equal and returns the first of, Math.Max is the
    // positive one and Math.Min the negative one: their sum, which is negative
    // only when both are.
    private static SqlExpression Extreme(
        bool greatest,
        SqlExpression left,
        SqlExpression right
    )
    {
        SqlExpression extreme =
            greatest || !(MayBeNaN(left) || MayBeNaN(right))
                ? new SqlFunction(
                    greatest ? "GREATEST" : "LEAST",
                    [left, right],
                    left.Type
                )
                : Negated(
                    new SqlFunction(
                        "GREATEST",
                        [Opposite(left), Opposite(right)],
                        left.Type
                    )
                );
        if (!MayBeZero(left) || !MayBeZero(right))
        {
            return extreme;
        }
        SqlExpression zero = greatest
            ? Calculate("+", left, right)
            : Negated(Calculate("-", Opposite(left), right));
        // A constant that may be zero is zero.
        SqlExpression zeros = new[] { left, right }
            .Where(value => value is not SqlConstant)
            .Select(value => Compare("=", value, Integer(0)))
            .Aggregate((first, second) => Logical("AND", first, second));
        return new SqlCase([new SqlWhen(zeros, zero)], extreme, left.Type);
    }

    // -x, of a constant the constant of the other sign: -- would start a comment.
    private static SqlExpression Opposite(SqlExpression value)
    {
        return value switch
        {
            SqlConstant { Value: double number } => new SqlConstant(-number, value.Type),
            SqlConstant { Value: float number } => new SqlConstant(-number, value.Type),
            _ => Negated(value),
        };
    }

    private static bool MayBeZero(SqlExpression value)
    {
        return value switch
        {
            SqlConstant { Value: double number } => number == 0,
            SqlConstant { Value: float number } => number == 0,
            _ => true,
        };
    }

    // Math.Clamp(value, min, max) throws when min is greater than max, where
    // LEAST(GREATEST(value, min), max) is max: the statement fails on such a row.
    // Two constant bounds in order need no test. A floating-point value is compared
    // as C# compares it, a NaN staying what it is and a NaN bound confining nothing.
    private static SqlExpression Clamped(
        IReadOnlyList<SqlExpression> arguments,
        Type type
    )
    {
        SqlExpression value = arguments[0];
        SqlExpression min = arguments[1];
        SqlExpression max = arguments[2];
        List<SqlWhen> whens = [];
        if (!IsOrdered(min, max))
        {
            whens.Add(
                new SqlWhen(
                    Ordered(Compare(">", min, max)),
                    Failure(
                        "Math.Clamp: min cannot be greater than max.",
                        ScalarTypes.Number(ScalarTypes.Underlying(type)),
                        type
                    )
                )
            );
        }
        if (!arguments.Any(MayBeNaN))
        {
            SqlFunction clamped = new(
                "LEAST",
                [new SqlFunction("GREATEST", [value, min], type), max],
                type
            );
            return whens.Count == 0 ? clamped : new SqlCase(whens, clamped, type);
        }
        whens.Add(new SqlWhen(Ordered(Compare("<", value, min)), min));
        whens.Add(new SqlWhen(Ordered(Compare(">", value, max)), max));
        return new SqlCase(whens, value, type);
    }

    // Whether two bounds are constants in their order.
    private static bool IsOrdered(SqlExpression min, SqlExpression max)
    {
        return min is SqlConstant { Value: IComparable low }
            && max is SqlConstant { Value: object high }
            && low.CompareTo(high) <= 0;
    }
}
