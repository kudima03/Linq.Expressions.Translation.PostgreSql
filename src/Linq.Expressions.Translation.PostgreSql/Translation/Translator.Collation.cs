using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    private static readonly HashSet<string> Sorts =
    [
        nameof(Queryable.Order),
        nameof(Queryable.OrderDescending),
        nameof(Queryable.OrderBy),
        nameof(Queryable.OrderByDescending),
        nameof(Queryable.ThenBy),
        nameof(Queryable.ThenByDescending),
        nameof(Queryable.MinBy),
        nameof(Queryable.MaxBy),
    ];

    // StringComparer.Ordinal compares UTF-16 code units. The "C" collation compares
    // the bytes of UTF-8, which is the order of code points: the same order, except
    // that a character above U+FFFF, a surrogate pair from U+D800 in UTF-16, comes
    // before U+E000..U+FFFF there and after them here. The key of the ordinal order
    // is therefore the text with U+D7FF, the last character before the surrogates,
    // put before every such character, in the "C" collation: it then sorts after
    // every character below U+D800, and after U+D7FF itself by the character that
    // follows, and before U+E000. Taking the marker away from before those
    // characters gives the text back, as an extreme of the keys needs.
    private static readonly SqlConstant Astral = Text("([\\U00010000-\\U0010FFFF])");

    private static readonly SqlFragment Prefixed = new("E'\\ud7ff\\\\1'", typeof(string));

    private static readonly SqlFragment Prefix = new(
        "E'\\ud7ff([\\\\U00010000-\\\\U0010FFFF])'",
        typeof(string)
    );

    // The key a text is sorted and compared by in an order: in the "C" collation,
    // the text itself for the order of code points, which that collation is.
    private static SqlExpression Keyed(SqlExpression text, TextOrder order)
    {
        return order == TextOrder.Collated ? text : new SqlCollation(Key(text, order));
    }

    // The key without its collation, which the other side of a comparison gives it.
    private static SqlExpression Key(SqlExpression text, TextOrder order)
    {
        return order != TextOrder.CodeUnits
            ? text
            : text switch
            {
                SqlConstant { Value: string value } => Text(Keyed(value)),
                SqlConstant => text,
                _ => Replaced(text, Astral, Prefixed),
            };
    }

    // The key of a constant text: U+D7FF before every surrogate pair.
    private static string Keyed(string text)
    {
        return string.Concat(
            text.Select(character =>
                char.IsHighSurrogate(character)
                    ? "\ud7ff" + character
                    : character.ToString()
            )
        );
    }

    // The text of an extreme of the keys of an order, in the collation of the
    // database: the key of the ordinal order without its markers.
    private static SqlExpression Restored(
        SqlExpression key,
        bool nullable,
        TextOrder order
    )
    {
        return order == TextOrder.Collated
            ? key
            : new SqlCollation(
                order == TextOrder.CodePoints
                    ? key
                    : new SqlFunction(
                        "REGEXP_REPLACE",
                        [key, Prefix, Text("\\1"), Text("g")],
                        typeof(string),
                        nullable
                    ),
                "default"
            );
    }

    // The other side of a comparison, or the separator of a join, whose first side
    // is collated: it takes that collation, unless a collation is written in it, as
    // in an extreme restored to "default", which PostgreSQL does not let meet the
    // first as two explicit ones. It is then collated too.
    private static SqlExpression Collated(SqlExpression text)
    {
        return text.Any(operand => operand is SqlCollation)
            ? new SqlCollation(text)
            : text;
    }

    private static SqlFunction Replaced(
        SqlExpression text,
        SqlExpression pattern,
        SqlExpression replacement
    )
    {
        return new SqlFunction(
            "REGEXP_REPLACE",
            [text, pattern, replacement, Text("g")],
            typeof(string),
            text.Nullable
        );
    }

    // The order a comparer asks for: StringComparer.Ordinal and
    // PostgreSqlCollation.C are the comparers that have one of their own.
    private static TextOrder Order(Expression? comparer)
    {
        object? value = (comparer as ConstantExpression)?.Value;
        return ReferenceEquals(value, StringComparer.Ordinal) ? TextOrder.CodeUnits
            : ReferenceEquals(value, PostgreSqlCollation.C) ? TextOrder.CodePoints
            : TextOrder.Collated;
    }

    // The order of a sort by its comparer; any other comparer stays rejected.
    private static TextOrder Sorted(MethodCallExpression call)
    {
        return Sorts.Contains(call.Method.Name)
            ? Order(call.Arguments[^1])
            : TextOrder.Collated;
    }

    // CompareOrdinal(a, b) and PostgreSqlCollation.C.Compare(a, b) compared with 0
    // are a comparison of a with b in the order of the comparer.
    private static MethodCallExpression? Ordinal(Expression left, Expression right)
    {
        return
            left is MethodCallExpression { Arguments.Count: 2 } call
            && Compared(call) != TextOrder.Collated
            && right is ConstantExpression { Value: 0 }
            ? call
            : null;
    }

    private static TextOrder Compared(MethodCallExpression call)
    {
        return call.Method.Name == nameof(string.CompareOrdinal)
            && call.Method.DeclaringType == typeof(string)
                ? TextOrder.CodeUnits
            : Order(call.Object) == TextOrder.CodePoints ? TextOrder.CodePoints
            : TextOrder.Collated;
    }

    // Both rank null below every string: a null lesser side makes < and <= true,
    // unless the greater side is null too and the comparison is strict.
    private SqlExpression Ranked(MethodCallExpression call, string symbol)
    {
        TextOrder order = Compared(call);
        SqlExpression left = Sql(call.Arguments[0]);
        SqlExpression right = Sql(call.Arguments[1]);
        SqlExpression comparison = new SqlBinary(
            symbol,
            SqlBinaryKind.Comparison,
            Keyed(left, order),
            Collated(Key(right, order)),
            typeof(bool),
            left.Nullable || right.Nullable
        );
        bool less = symbol is "<" or "<=";
        SqlExpression lesser = less ? left : right;
        SqlExpression greater = less ? right : left;
        if (!lesser.Nullable)
        {
            return comparison;
        }
        SqlExpression missing = new SqlIsNull(lesser, false);
        return Logical(
            "OR",
            symbol is "<" or ">" && greater.Nullable
                ? Logical("AND", missing, new SqlIsNull(greater, true))
                : missing,
            comparison
        );
    }
}
