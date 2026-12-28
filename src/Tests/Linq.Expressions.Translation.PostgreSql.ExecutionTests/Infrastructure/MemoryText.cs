using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests.Infrastructure;

// The functions of PostgreSqlText in memory, by PostgreSQL's definitions: strict, and
// counting code points. Its case mappings are those of Unicode, which .NET has none of:
// TextFunctionSemanticsTests compares them with the Unicode Character Database.
public static class MemoryText
{
    public static string? RemoveCharacters(string? text, (Rune First, Rune Last)[] ranges)
    {
        return text is null
            ? null
            : Written(
                text.EnumerateRunes()
                    .Where(character =>
                        !ranges.Any(range =>
                            range.First <= character && character <= range.Last
                        )
                    )
            );
    }

    public static string? Lpad(string? text, int length, string fill)
    {
        return text is null
            ? null
            : Padding(text, length, fill) + Cut(text, length, fill);
    }

    public static string? Rpad(string? text, int length, string fill)
    {
        return text is null
            ? null
            : Cut(text, length, fill) + Padding(text, length, fill);
    }

    public static string? SplitPart(string? text, string delimiter, int n)
    {
        if (text is null)
        {
            return null;
        }
        ArgumentOutOfRangeException.ThrowIfZero(n);
        string[] parts = text.Split(delimiter);
        return parts.ElementAtOrDefault(n > 0 ? n - 1 : parts.Length + n) ?? string.Empty;
    }

    private static string Cut(string text, int length, string fill)
    {
        return fill.Length == 0 && length > text.EnumerateRunes().Count()
            ? text
            : Written(text.EnumerateRunes().Take(length));
    }

    private static string Padding(string text, int length, string fill)
    {
        int missing = length - text.EnumerateRunes().Count();
        return missing <= 0 || fill.Length == 0
            ? string.Empty
            : Written(
                Enumerable
                    .Repeat(fill, missing)
                    .SelectMany(repeated => repeated.EnumerateRunes())
                    .Take(missing)
            );
    }

    private static string Written(IEnumerable<Rune> characters)
    {
        return string.Concat(characters);
    }
}
