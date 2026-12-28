using System.Reflection;
using System.Text.RegularExpressions;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests.Infrastructure;

// PostgreSqlRegex computed by .NET's Regex, for the patterns both dialects read
// alike: \y, \Y and $ are written as .NET writes them, and the classes are ASCII, as
// in the "C" collation. .NET matches UTF-16 code units, so the texts hold none above
// U+FFFF, and by the first alternative, so the patterns have to match the same text
// either way.
public static partial class Reference
{
    private static MethodCallExpression Matched(
        MethodCallExpression call,
        Func<Expression, Expression> visit
    )
    {
        MethodInfo counterpart = typeof(Reference).GetMethod(
            call.Method.Name,
            BindingFlags.NonPublic | BindingFlags.Static,
            [.. call.Method.GetParameters().Select(parameter => parameter.ParameterType)]
        )!;
        return Expression.Call(counterpart, call.Arguments.Select(visit));
    }

    private static bool RegexpLike(string? text, string pattern)
    {
        return text is not null && Read(pattern).IsMatch(text);
    }

    private static string? RegexpSubstr(string? text, string pattern)
    {
        return RegexpSubstr(text, pattern, 0);
    }

    private static string? RegexpSubstr(string? text, string pattern, int subexpression)
    {
        return
            text is not null
            && Read(pattern).Match(text).Groups[subexpression] is { Success: true } group
            ? group.Value
            : null;
    }

    private static string? RegexpReplace(string? text, string pattern, string replacement)
    {
        return text is null
            ? null
            : Read(pattern)
                .Replace(
                    text,
                    match =>
                        References()
                            .Replace(
                                replacement,
                                part =>
                                    part.Value[1] == '\\' ? "\\"
                                    : part.Value[1] == '&' ? match.Value
                                    : match.Groups[part.Value[1] - '0'].Value
                            )
                );
    }

    private static Regex Read(string pattern)
    {
        return new Regex(
            End()
                .Replace(pattern, @"\z")
                .Replace(@"\y", @"\b", StringComparison.Ordinal)
                .Replace(@"\Y", @"\B", StringComparison.Ordinal),
            RegexOptions.ECMAScript
        );
    }

    // A $ that is neither escaped nor in a class: at the end of a group or a pattern.
    [GeneratedRegex(@"(?<!\\)\$(?=\)|\z)")]
    private static partial Regex End();

    [GeneratedRegex(@"\\[1-9&\\]")]
    private static partial Regex References();
}
