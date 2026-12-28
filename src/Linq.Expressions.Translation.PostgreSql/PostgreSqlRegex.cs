using System.Diagnostics.CodeAnalysis;

namespace Linq.Expressions.Translation.PostgreSql;

// PostgreSQL's regular expressions, whose dialect is not that of .NET's Regex. The
// pattern is an advanced regular expression (ARE), as PostgreSQL documents it, and
// may start with its embedded options ("(?i)", "(?n)", "(?p)", "(?w)", "(?x)").
// What differs from Perl and .NET most:
// - an alternation takes the longest match, not the first alternative that matches
//   ("a|ab" matches "ab" of "ab"), and a whole expression is greedy or not as its
//   first quantifier is ("a*?b*" matches nothing of "aabb");
// - "." and "[^a]" match a line feed, and "$" only the end of the text;
// - "\y" and "\Y" are the word boundary and its opposite, "\b" is a backspace and
//   "\B" a backslash;
// - a count of a repetition is at most 255.
// The text is matched in the "C" collation, whatever that of the column or the
// database: by code point in a UTF-8 database, letters, digits, white space and case
// (\w, \d, \s, [[:alpha:]], (?i)) in ASCII only. What is read from it is in the
// collation of the database. NULL for any operand is NULL, which RegexpLike, a bool,
// reads as false. All of them exist only in expression trees and throw
// NotSupportedException when called.
public static class PostgreSqlRegex
{
    // text ~ pattern, which is REGEXP_LIKE(text, pattern): whether the pattern
    // matches anywhere in the text.
    public static bool RegexpLike(string? text, string pattern)
    {
        throw Marker.Called($"{nameof(PostgreSqlRegex)}.{nameof(RegexpLike)}");
    }

    // REGEXP_SUBSTR(text, pattern): the first match, NULL when there is none. An
    // empty match is an empty text.
    public static string? RegexpSubstr(string? text, string pattern)
    {
        throw Marker.Called($"{nameof(PostgreSqlRegex)}.{nameof(RegexpSubstr)}");
    }

    // REGEXP_SUBSTR(text, pattern, 1, 1, '', subexpression): what a capturing group
    // of the first match holds, the groups numbered from 1 by their opening
    // parentheses; 0 is the whole match. NULL when nothing matches, when the group
    // took no part in the match, which a group that matched an empty text did, and
    // when the pattern has fewer groups, except that group 1 of a pattern without
    // groups is the whole match.
    public static string? RegexpSubstr(string? text, string pattern, int subexpression)
    {
        throw Marker.Called($"{nameof(PostgreSqlRegex)}.{nameof(RegexpSubstr)}");
    }

    // REGEXP_REPLACE(text, pattern, replacement, 'g'): every match replaced, from
    // left to right without overlap; after an empty match the search moves on by one
    // character. In the replacement "\1" to "\9" are the groups, an empty text for
    // one that took no part, "\&" is the whole match and "\\" a backslash; anything
    // else, "$1" included, is itself, so a text with its backslashes doubled is
    // literal.
    [return: NotNullIfNotNull(nameof(text))]
    public static string? RegexpReplace(string? text, string pattern, string replacement)
    {
        throw Marker.Called($"{nameof(PostgreSqlRegex)}.{nameof(RegexpReplace)}");
    }
}
