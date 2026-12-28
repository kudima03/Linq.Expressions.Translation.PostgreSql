using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The .NET members that LPAD, RPAD and REPEAT compute once their arguments are kept to
// what .NET accepts.
internal sealed partial class Translator
{
    // PadLeft and PadRight return a text as long as the width or longer whole, where
    // LPAD and RPAD cut it: the length is never below that of the text.
    private SqlFunction Padded(string name, MethodCallExpression call)
    {
        SqlExpression text = Sql(call.Object!);
        return new SqlFunction(
            name,
            [
                text,
                new SqlFunction(
                    "GREATEST",
                    [
                        Counted(
                            Sql(call.Arguments[0]),
                            $"{call.Method.Name}: the width cannot be negative."
                        ),
                        new SqlFunction("LENGTH", [text], typeof(int)),
                    ],
                    typeof(int)
                ),
                call.Arguments.Count == 1 ? Text(" ") : Sql(call.Arguments[1]),
            ],
            typeof(string)
        );
    }

    // string.Concat(Enumerable.Repeat(value, count)) and new string(character, count).
    private static SqlFunction Repeated(SqlExpression text, SqlExpression count)
    {
        return new SqlFunction(
            "REPEAT",
            [text, Counted(count, "Repeat: the count cannot be negative.")],
            typeof(string)
        );
    }

    // A count .NET throws on when it is negative, where PostgreSQL takes it for 0: the
    // statement fails when a row reaches it.
    private static SqlExpression Counted(SqlExpression count, string message)
    {
        SqlExpression failure = Failure(message, "integer", typeof(int));
        return count is SqlConstant { Value: int number }
            ? number < 0
                ? failure
                : count
            : new SqlCase(
                [new SqlWhen(Compare("<", count, Integer(0)), failure)],
                count,
                typeof(int)
            );
    }
}
