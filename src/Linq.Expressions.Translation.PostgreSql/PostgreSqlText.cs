using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Linq.Expressions.Translation.PostgreSql;

// The text functions of PostgreSQL that no .NET member computes. A character is a
// code point, as PostgreSQL counts them, and a null argument gives null. They exist
// only in expression trees and throw NotSupportedException when called.
public static class PostgreSqlText
{
    // UPPER(text COLLATE "pg_unicode_fast"): the default upper case of the Unicode
    // Standard, with the full mappings (SpecialCasing.txt) and no language, so that
    // 'ß' is 'SS', where ToUpper maps a character to a single one. The collation
    // came with PostgreSQL 18 and needs a UTF-8 database.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Upper(string? text)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(Upper)}");
    }

    // LOWER(text COLLATE "pg_unicode_fast"): the default lower case of the Unicode
    // Standard, with the full mappings and no language, and a capital sigma that ends
    // a word as the final sigma. As Upper, from PostgreSQL 18 on.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Lower(string? text)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(Lower)}");
    }

    // CASEFOLD(text COLLATE "pg_unicode_fast"): the default case folding of the
    // Unicode Standard, the full one (statuses C and F of CaseFolding.txt), under
    // which texts that differ only in case are equal. As Upper, from PostgreSQL 18 on.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Casefold(string? text)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(Casefold)}");
    }

    // REGEXP_REPLACE(text, '[...]', '', 'g'): the text without the characters of the
    // ranges, each from its first to its last code point. The ranges are a constant
    // or a captured array; none of them remove nothing.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? RemoveCharacters(string? text, (Rune First, Rune Last)[] ranges)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(RemoveCharacters)}");
    }

    // LPAD(text, length, fill): the fill repeated before the text up to the length,
    // its last repetition cut to fit. A text longer than the length is cut to its
    // first characters, where PadLeft keeps it, and an empty fill adds nothing.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Lpad(string? text, int length, string fill)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(Lpad)}");
    }

    // RPAD(text, length, fill): as Lpad, with the fill after the text.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Rpad(string? text, int length, string fill)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(Rpad)}");
    }

    // SPLIT_PART(text, delimiter, n): the part of the text numbered n, from 1, or from
    // the end with a negative number (PostgreSQL 14 or later). A part there is none of
    // is the empty text, where an index past Split throws, an empty delimiter splits
    // nothing, and the number 0 fails the statement.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? SplitPart(string? text, string delimiter, int n)
    {
        throw Marker.Called($"{nameof(PostgreSqlText)}.{nameof(SplitPart)}");
    }
}
