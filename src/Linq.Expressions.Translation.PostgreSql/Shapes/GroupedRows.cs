using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Shapes;

// The rows a query groups: the aliases of its sources and a column of one of them.
// PostgreSQL computes an aggregate in the SELECT whose columns it reads, so one over
// a group that reads only columns of a query around it is that query's. Every keeps
// each row and reads a column of the group's own: as its FILTER, it holds the
// aggregate where it is written.
internal sealed class GroupedRows(IReadOnlySet<string> aliases, SqlColumn? column)
{
    public SqlExpression? Every { get; } =
        column is null ? null : new SqlIsNull(new SqlIsNull(column, false), true);

    public bool Own(SqlExpression value)
    {
        return aliases.Overlaps(SqlWriter.Aliases(value));
    }

    // Whether a value reads columns, also in a subquery, but none of these rows.
    public bool IsForeign(SqlExpression value)
    {
        IReadOnlySet<string> read = SqlWriter.Aliases(value);
        return read.Count > 0 && !aliases.Overlaps(read);
    }
}
