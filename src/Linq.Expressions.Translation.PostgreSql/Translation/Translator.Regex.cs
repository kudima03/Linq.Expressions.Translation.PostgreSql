using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    // The regular expressions of PostgreSqlRegex. The collation of the text decides
    // what a letter, a digit, a white space and the other case of a letter are, and a
    // nondeterministic one is refused: in "C" they are those of ASCII, in every
    // database. A text read from the match would keep that collation, under which
    // UPPER and LOWER map only ASCII, so it is given that of the database.
    private SqlExpression Regex(MethodCallExpression call)
    {
        SqlExpression text = new SqlCollation(Sql(call.Arguments[0]));
        List<SqlExpression> operands =
        [
            .. call.Arguments.Skip(1).Select(Sql).Select(Collated),
        ];
        bool nullable = text.Nullable || operands.Any(operand => operand.Nullable);
        if (call.Method.Name == nameof(PostgreSqlRegex.RegexpLike))
        {
            return new SqlBinary(
                "~",
                SqlBinaryKind.Comparison,
                text,
                operands[0],
                typeof(bool),
                nullable
            );
        }
        // The first match from the first character, with no flag, and its group.
        bool replaced = call.Method.Name == nameof(PostgreSqlRegex.RegexpReplace);
        return new SqlCollation(
            replaced
                ? new SqlFunction(
                    "REGEXP_REPLACE",
                    [text, .. operands, Text("g")],
                    typeof(string),
                    nullable
                )
                : new SqlFunction(
                    "REGEXP_SUBSTR",
                    operands.Count == 1
                        ? [text, operands[0]]
                        :
                        [
                            text,
                            operands[0],
                            Integer(1),
                            Integer(1),
                            Text(string.Empty),
                            operands[1],
                        ],
                    typeof(string),
                    true
                ),
            "default"
        );
    }
}
