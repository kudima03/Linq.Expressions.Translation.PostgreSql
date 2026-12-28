using System.Linq.Expressions;
using System.Reflection;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    // ROUND rounds a numeric half away from zero and a double by the platform's rule,
    // so the half-way case, an exact .5 fraction of the value scaled to the digits, is
    // decided explicitly: half to even, as .NET does by default, or away from zero.
    // The digits may be computed for each row: the scale is then a power of ten in
    // numeric, which is exact, while a double is scaled by constant digits only. ROUND
    // and TRUNC pad a value with zeros to the digits, which may be more of them than
    // a System.Decimal holds beside its integer part, so the zeros are trimmed.
    private static SqlExpression Rounded(
        MethodCallExpression call,
        IReadOnlyList<SqlExpression> arguments
    )
    {
        SqlExpression value = arguments[0];
        ParameterInfo[] parameters = call.Method.GetParameters();
        MidpointRounding mode =
            parameters[^1].ParameterType == typeof(MidpointRounding)
                ? Mode(call)
                : MidpointRounding.ToEven;
        SqlExpression digits =
            parameters.Length > 1 && parameters[1].ParameterType == typeof(int)
                ? arguments[1]
                : Integer(0);
        Type type = call.Type;
        bool floating = type == typeof(double);
        bool whole = digits is SqlConstant { Value: 0 };
        bool scaledResult = floating || whole;
        SqlExpression scaled = whole
            ? value
            : Calculate("*", value, Factor(digits, type));
        SqlExpression truncated = new SqlFunction("TRUNC", [scaled], type);
        SqlExpression half = Compare(
            "=",
            new SqlFunction("ABS", [Calculate("-", scaled, truncated)], type),
            new SqlConstant(floating ? 0.5 : 0.5m, type)
        );
        SqlExpression condition =
            mode == MidpointRounding.AwayFromZero
                ? half
                : Logical(
                    "AND",
                    half,
                    Compare(
                        "=",
                        new SqlFunction(
                            "MOD",
                            [
                                floating
                                    ? new SqlCast(truncated, "numeric", typeof(decimal))
                                    : truncated,
                                Integer(2),
                            ],
                            typeof(decimal)
                        ),
                        Integer(0)
                    )
                );
        SqlExpression tie =
            mode == MidpointRounding.AwayFromZero
                ? Calculate("+", truncated, new SqlFunction("SIGN", [scaled], type))
            : scaledResult ? truncated
            : new SqlFunction("TRUNC", [value, digits], type);
        SqlExpression rounded = new SqlCase(
            [new SqlWhen(condition, tie)],
            scaledResult
                ? new SqlFunction("ROUND", [scaled], type)
                : new SqlFunction("ROUND", [value, digits], type),
            type
        );
        return digits is not SqlConstant ? new SqlFunction("TRIM_SCALE", [rounded], type)
            : floating && !whole ? Calculate("/", rounded, Factor(digits, type))
            : rounded;
    }

    private static MidpointRounding Mode(MethodCallExpression call)
    {
        return
            call.Arguments[^1] is ConstantExpression { Value: MidpointRounding mode }
            && mode is MidpointRounding.ToEven or MidpointRounding.AwayFromZero
            ? mode
            : throw Unsupported.Method(call.Method);
    }

    private static SqlExpression Factor(SqlExpression digits, Type type)
    {
        return digits is SqlConstant { Value: int places }
            ? type == typeof(double)
                ? new SqlConstant(Math.Pow(10, places), typeof(double))
                : new SqlConstant(Scale(places), typeof(decimal))
            : type == typeof(double)
                ? throw new NotSupportedException(
                    "Math.Round of a double to a computed number of digits is not supported: PostgreSQL rounds a numeric only to digits, and a double is scaled by a constant power of ten."
                )
                : new SqlFunction(
                    "POWER",
                    [new SqlCast(Integer(10), "numeric", type), digits],
                    type
                );
    }

    private static decimal Scale(int digits)
    {
        decimal factor = 1m;
        for (int index = 0; index < Math.Abs(digits); index++)
        {
            factor *= 10m;
        }
        return digits < 0 ? 1m / factor : factor;
    }
}
