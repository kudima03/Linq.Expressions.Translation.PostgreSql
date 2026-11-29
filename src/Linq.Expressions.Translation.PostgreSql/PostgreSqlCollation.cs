namespace Linq.Expressions.Translation.PostgreSql;

// The collations of PostgreSQL that no .NET comparer names. In an expression tree
// the comparer marks COLLATE of the text it orders or compares: where a string
// comparer is taken (OrderBy, ThenBy and their descending forms, Order, Min, Max,
// MinBy, MaxBy, the order of a window, of the elements of a group and of
// string.Join) and as C.Compare(a, b) compared with 0. Unlike the other markers it
// is a comparer of its own, which orders in memory as PostgreSQL does.
public static class PostgreSqlCollation
{
    // COLLATE "C": the order of the bytes of the text, which in UTF-8 is the order
    // of its code points. StringComparer.Ordinal orders UTF-16 code units, where a
    // character above U+FFFF, a surrogate pair, comes before U+E000..U+FFFF. A null
    // is below every string, as for every .NET comparer.
    public static IComparer<string?> C { get; } = new CodePoints();

    private sealed class CodePoints : IComparer<string?>
    {
        public int Compare(string? x, string? y)
        {
            if (x is null || y is null)
            {
                return (x is null ? 0 : 1) - (y is null ? 0 : 1);
            }
            System.Text.StringRuneEnumerator left = x.EnumerateRunes();
            System.Text.StringRuneEnumerator right = y.EnumerateRunes();
            while (true)
            {
                bool first = left.MoveNext();
                bool second = right.MoveNext();
                if (!first || !second)
                {
                    return first.CompareTo(second);
                }
                int order = left.Current.CompareTo(right.Current);
                if (order != 0)
                {
                    return order;
                }
            }
        }
    }
}
