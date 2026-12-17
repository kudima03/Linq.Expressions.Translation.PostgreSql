using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// A nullable value written so that an index on it serves a filter. A conditional
// that is NULL where a value is NULL and that value otherwise, x == null ? null :
// x.Value, or x != null ? (DateTime?)DateTime.SpecifyKind(x.Value, DateTimeKind.Utc)
// : null, is the value: CASE WHEN x IS NULL THEN NULL ELSE x END has the value of x
// on every row, but no index on x serves a comparison through it. A value equal to a
// constant that is not NULL is false where the value is NULL, as in C#: as a filter
// it is =, which an index serves, and only as a value IS NOT DISTINCT FROM, which no
// index has as an operator.
internal sealed partial class Translator
{
    private static SqlExpression Matched(
        SqlExpression one,
        SqlExpression other,
        bool negated
    )
    {
        SqlBinary distinct = Distinct(one, other, negated);
        return
            !negated
            && (
                one is SqlConstant { Value: not null }
                || other is SqlConstant { Value: not null }
            )
            ? new SqlMatch(
                new SqlBinary(
                    "=",
                    SqlBinaryKind.Comparison,
                    one,
                    other,
                    typeof(bool),
                    true
                ),
                distinct
            )
            : distinct;
    }

    private static SqlExpression Unguarded(SqlExpression value)
    {
        if (
            value is not SqlCase { Whens: [SqlWhen guard] } conditional
            || guard.Condition is not SqlIsNull test
            || test.Operand.Any(operand => operand.IsVolatile)
        )
        {
            return value;
        }
        (SqlExpression missing, SqlExpression present) = test.Negated
            ? (conditional.Otherwise, guard.Result)
            : (guard.Result, conditional.Otherwise);
        return
            IsNull(missing)
            && ValueOf(present, SqlWriter.Text(test.Operand)) is SqlExpression guarded
            ? guarded
            : value;
    }

    // The value read where the guarded one is not NULL, given only the kind it is of
    // or required (Nullable<T>.Value) there, with the guarded value in its place.
    private static SqlExpression? ValueOf(SqlExpression present, string guarded)
    {
        return present switch
        {
            SqlRequired required => ValueOf(required.Operand, guarded),
            SqlUtc universal => ValueOf(universal.Operand, guarded) is SqlExpression value
                ? new SqlUtc(value)
                : null,
            SqlUnkinded unkinded => ValueOf(unkinded.Operand, guarded)
                is SqlExpression value
                ? new SqlUnkinded(value)
                : null,
            _ => SqlWriter.Text(present) == guarded ? present : null,
        };
    }
}
