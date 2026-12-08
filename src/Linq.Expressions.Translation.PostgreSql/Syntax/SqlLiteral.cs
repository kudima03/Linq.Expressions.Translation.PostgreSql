using System.Globalization;
using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal static class SqlLiteral
{
    private const string Seconds = "HH:mm:ss.FFFFFF";

    public static string Render(object? value)
    {
        return value switch
        {
            null => "NULL",
            bool flag => flag ? "TRUE" : "FALSE",
            string text => Text(text),
            char character => Text(character.ToString()),
            Enum member => Convert
                .ChangeType(
                    member,
                    Enum.GetUnderlyingType(member.GetType()),
                    CultureInfo.InvariantCulture
                )
                .ToString()!,
            decimal number => Exact(Number(number)),
            double number => Floating(number),
            float number => Single(number),
            Guid guid => $"UUID '{guid}'",
            DateTime moment => Timestamp(moment),
            DateTimeOffset moment =>
                $"TIMESTAMPTZ '{Precise(moment.DateTime)}{Offset(moment)}'",
            DateOnly day =>
                $"DATE '{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'",
            TimeOnly time =>
                $"TIME '{Whole(time).ToString(Seconds, CultureInfo.InvariantCulture)}'",
            TimeSpan span => $"INTERVAL '{Duration(span)}'",
            byte[] bytes => $"BYTEA '\\x{Convert.ToHexString(bytes).ToLowerInvariant()}'",
            Array items => Items(items),
            IFormattable number when value.GetType().IsPrimitive || value is decimal =>
                number.ToString(null, CultureInfo.InvariantCulture),
            _ => throw new NotSupportedException(
                $"Constants of type '{value.GetType().Name}' cannot be rendered as SQL literals."
            ),
        };
    }

    private static string Text(string text)
    {
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                "PostgreSQL text cannot contain the NUL character."
            );
        }
        if (text.Where((character, index) => IsLone(text, index)).Any())
        {
            throw new NotSupportedException(
                "PostgreSQL text cannot contain a lone surrogate, which is no character and has no UTF-8 encoding."
            );
        }
        if (!text.Any(IsInvisible))
        {
            return "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
        }
        StringBuilder escaped = new("E'");
        foreach (char character in text)
        {
            _ = escaped.Append(
                character switch
                {
                    '\'' => "''",
                    '\\' => "\\\\",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    '\b' => "\\b",
                    '\f' => "\\f",
                    // \x writes a byte, which is no UTF-8 character above 0x7f.
                    _ when char.IsControl(character) && character < 0x80 =>
                        $"\\x{(int)character:x2}",
                    _ when IsInvisible(character) => $"\\u{(int)character:x4}",
                    _ => character.ToString(),
                }
            );
        }
        return escaped.Append('\'').ToString();
    }

    // A surrogate that is not half of a pair: a high one without a low one after it,
    // or a low one without a high one before it.
    private static bool IsLone(string text, int index)
    {
        char character = text[index];
        return char.IsHighSurrogate(character)
            ? index + 1 == text.Length || !char.IsLowSurrogate(text[index + 1])
            : char.IsLowSurrogate(character)
                && (index == 0 || !char.IsHighSurrogate(text[index - 1]));
    }

    // A control character or a white-space character other than the space is written
    // as an escape, so that the statement shows it and stays a single line.
    private static bool IsInvisible(char character)
    {
        return char.IsControl(character)
            || (char.IsWhiteSpace(character) && character != ' ');
    }

    // A whole decimal or double is written with its point, as a number without one
    // is an integer to PostgreSQL, which divides integers without a remainder; the
    // point alone keeps the scale of a decimal.
    private static string Exact(string digits)
    {
        return
            digits.Contains('.', StringComparison.Ordinal)
            || digits.Contains('E', StringComparison.Ordinal)
            ? digits
            : digits + ".";
    }

    // A decimal as its digits, for where a numeric operand beside it types it.
    public static string Number(decimal number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }

    // A number of a fractional type as its digits alone, for where an operand beside
    // it, a cast or a column types it; null for one that has no digits: NaN, an
    // infinity, or the negative zero, whose sign the integer -0 would lose.
    public static string? Digits(object? value)
    {
        return value switch
        {
            decimal number => Number(number),
            double number when double.IsFinite(number) && !IsNegativeZero(number) =>
                number.ToString(null, CultureInfo.InvariantCulture),
            float number when float.IsFinite(number) && !IsNegativeZero(number) =>
                number.ToString(null, CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    // A floating-point number without digits as the text a cast reads it from.
    public static string Quoted(double number)
    {
        return double.IsNaN(number) ? "'NaN'"
            : double.IsPositiveInfinity(number) ? "'Infinity'"
            : double.IsNegativeInfinity(number) ? "'-Infinity'"
            : "'-0'";
    }

    private static bool IsNegativeZero(double number)
    {
        return number == 0 && double.IsNegative(number);
    }

    // A double is a numeric literal, which PostgreSQL converts to the double
    // precision of the operand beside it; a float is always cast, as a real beside a
    // numeric literal would be computed in double precision.
    private static string Floating(double number)
    {
        return Digits(number) is string digits
            ? Exact(digits)
            : $"CAST({Quoted(number)} AS double precision)";
    }

    private static string Single(float number)
    {
        return $"CAST({Digits(number) ?? Quoted(number)} AS real)";
    }

    // A DateTime is a timestamp whatever its kind, as C# compares DateTime values by
    // their ticks; converted to a DateTimeOffset, a Utc constant is evaluated with its
    // zero offset. A Local one has no equivalent that survives a change of zone.
    private static string Timestamp(DateTime moment)
    {
        return moment.Kind == DateTimeKind.Local
            ? throw new NotSupportedException(
                "DateTime constants of kind Local have no PostgreSQL equivalent."
            )
            : $"TIMESTAMP '{Precise(moment)}'";
    }

    // A time of day or a duration of a whole number of microseconds, as its type.
    private static TimeOnly Whole(TimeOnly time)
    {
        _ = Whole(time.Ticks, "times");
        return time;
    }

    private static string Precise(DateTime moment)
    {
        _ = Whole(moment.Ticks, "timestamps");
        return moment.ToString("yyyy-MM-dd " + Seconds, CultureInfo.InvariantCulture);
    }

    // PostgreSQL keeps microseconds: a value finer than one would be read back as
    // another value, truncated or rounded.
    private static long Whole(long ticks, string type)
    {
        return ticks % TimeSpan.TicksPerMicrosecond != 0
            ? throw new NotSupportedException(
                $"PostgreSQL {type} are limited to microsecond precision."
            )
            : ticks;
    }

    private static string Offset(DateTimeOffset moment)
    {
        return moment.Offset == TimeSpan.Zero
            ? "+00"
            : moment.ToString("zzz", CultureInfo.InvariantCulture);
    }

    private static string Duration(TimeSpan span)
    {
        _ = Whole(span.Ticks, "intervals");
        string date = span.Days == 0 ? string.Empty : $"{span.Days}D";
        decimal seconds =
            (decimal)(span.Ticks % TimeSpan.TicksPerMinute) / TimeSpan.TicksPerSecond;
        string time =
            (span.Hours == 0 ? string.Empty : $"{span.Hours}H")
            + (span.Minutes == 0 ? string.Empty : $"{span.Minutes}M")
            + (
                seconds == 0
                    ? string.Empty
                    : seconds.ToString(CultureInfo.InvariantCulture) + "S"
            );
        string text = date + (time.Length == 0 ? string.Empty : "T" + time);
        return text.Length == 0 ? "PT0S" : "P" + text;
    }

    // ARRAY[] has no element type; the empty array literal is cast by its context.
    // An array of PostgreSQL has its dimensions, each of one length: an array of
    // arrays is one of two dimensions, whose rows have to be of one length, and so
    // is an array of two dimensions, row by row. One of no element in a dimension
    // holds nothing.
    private static string Items(Array items)
    {
        return Extents(items).Contains(0) ? "'{}'" : Dimension(items, []);
    }

    private static string Dimension(Array items, int[] indices)
    {
        return "ARRAY["
            + string.Join(
                ", ",
                Enumerable
                    .Range(0, items.GetLength(indices.Length))
                    .Select(index => (int[])[.. indices, index])
                    .Select(position =>
                        position.Length == items.Rank
                            ? Render(items.GetValue(position))
                            : Dimension(items, position)
                    )
            )
            + "]";
    }

    // The lengths of an array in its dimensions, then in those of its elements when
    // they are arrays; a byte[] is a value, not an array.
    private static int[] Extents(Array items)
    {
        int[] own = [.. Enumerable.Range(0, items.Rank).Select(items.GetLength)];
        Type element = items.GetType().GetElementType()!;
        if (!element.IsArray || element == typeof(byte[]) || items.Length == 0)
        {
            return own;
        }
        List<int[]?> rows =
        [
            .. items.Cast<Array?>().Select(row => row is null ? null : Extents(row)),
        ];
        return rows.All(row => row is not null && row.SequenceEqual(rows[0]!))
            ? [.. own, .. rows[0]!]
            : throw new NotSupportedException(
                "An array of arrays that are not all of one length, or of a null one, has no PostgreSQL equivalent: the rows of a PostgreSQL array are of one length."
            );
    }
}
