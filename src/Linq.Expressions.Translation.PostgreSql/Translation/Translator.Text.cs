using System.Linq.Expressions;
using System.Text;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The text functions of PostgreSqlText, and the .NET members that LPAD, RPAD and
// REPEAT compute once their arguments are kept to what .NET accepts.
internal sealed partial class Translator
{
    // The collation whose case mappings are the full ones of Unicode, whatever the
    // locale of the database.
    private const string UnicodeCase = "pg_unicode_fast";

    private SqlExpression TextFunction(MethodCallExpression call)
    {
        return call.Method.Name switch
        {
            nameof(PostgreSqlText.RemoveCharacters) => Removed(
                Sql(call.Arguments[0]),
                call.Arguments[1]
            ),
            nameof(PostgreSqlText.Lpad) => TextFunction("LPAD", call),
            nameof(PostgreSqlText.Rpad) => TextFunction("RPAD", call),
            nameof(PostgreSqlText.SplitPart) => TextFunction("SPLIT_PART", call),
            _ => Cased(call.Method.Name.ToUpperInvariant(), Sql(call.Arguments[0])),
        };
    }

    // A function that is NULL when one of its arguments is.
    private SqlFunction TextFunction(string name, MethodCallExpression call)
    {
        List<SqlExpression> arguments = [.. call.Arguments.Select(Sql)];
        return new SqlFunction(
            name,
            arguments,
            typeof(string),
            arguments.Any(argument => argument.Nullable)
        );
    }

    // An explicit collation passes through a function to whatever reads its value,
    // where another one, "C" of an ordinal comparison, may not meet it: the value has
    // the collation of the database again, as a text column has it.
    private static SqlCollation Cased(string function, SqlExpression text)
    {
        return new SqlCollation(
            new SqlFunction(
                function,
                [new SqlCollation(text, UnicodeCase)],
                typeof(string),
                text.Nullable
            ),
            "default"
        );
    }

    // A bracket expression compares code points, whatever the collation, and written
    // in escapes it holds no character with a meaning of its own there.
    private static SqlExpression Removed(SqlExpression text, Expression ranges)
    {
        return ranges
                is not ConstantExpression { Value: (Rune First, Rune Last)[] characters }
                ? throw new NotSupportedException(
                    $"The ranges of '{nameof(PostgreSqlText)}.{nameof(PostgreSqlText.RemoveCharacters)}' have to be a constant array."
                )
            : characters.Length == 0 ? text
            : Replaced(
                text,
                Text("[" + string.Concat(characters.Select(Range)) + "]"),
                Text(string.Empty)
            );
    }

    private static string Range((Rune First, Rune Last) range)
    {
        return range.First > range.Last
            ? throw new NotSupportedException(
                $"The range of characters from U+{range.First.Value:X4} to U+{range.Last.Value:X4} is reversed."
            )
            : Escape(range.First) + "-" + Escape(range.Last);
    }

    private static string Escape(Rune character)
    {
        return character.IsBmp ? $"\\u{character.Value:x4}" : $"\\U{character.Value:x8}";
    }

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
