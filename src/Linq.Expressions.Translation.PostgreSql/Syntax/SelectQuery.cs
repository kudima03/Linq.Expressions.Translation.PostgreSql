using Linq.Expressions.Translation.PostgreSql.Shapes;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SelectQuery(SqlSource? from, Shape shape) : SqlQuery(shape)
{
    public SqlSource? From { get; set; } = from;

    public List<SqlJoin> Joins { get; } = [];

    public IEnumerable<string> Aliases =>
        Joins
            .Select(join => join.Source)
            .Prepend(From)
            .OfType<SqlSource>()
            .Select(source => source.Alias);

    // Ordering keys a derived table has to expose for the outer query to keep its order.
    public List<ProjectionColumn> Hidden { get; } = [];

    public SqlExpression? Where { get; set; }

    public IReadOnlyList<SqlExpression>? GroupBy { get; set; }

    public SqlExpression? Having { get; set; }

    public List<Ordering> Orderings { get; set; } = [];

    // The keys that break the ties of an order given to the rows, which come in an
    // order of their own that no ORDER BY states: the positions of the rows of an
    // in-memory sequence. They order nothing until the rows are sorted, or until the
    // first of their distinct values or groups are taken.
    public List<Ordering> Ties { get; set; } = [];

    // How many of the ordering keys, the trailing ones, come from an ordering before
    // the last OrderBy, which keeps them after its own keys and those of its ThenBy.
    public int Inherited { get; set; }

    public long? Limit { get; set; }

    public long? Offset { get; set; }

    public SqlExpression? Bound { get; set; }

    public bool Distinct { get; set; }

    // Whether the projection holds a window aggregate, which SQL allows only in a
    // projection, an order or a DISTINCT over it.
    public bool Windowed { get; set; }

    // The keys of DISTINCT ON, which keeps the first row of each key in ORDER BY order.
    public IReadOnlyList<SqlExpression>? DistinctOn { get; set; }

    // Whether ORDER BY orders the result, rather than only choosing the rows DISTINCT ON
    // keeps, as for UnionBy, whose result has no order.
    public bool IsOrdered { get; set; } = true;

    public bool IsPaged => Limit is not null || Offset is not null || Bound is not null;

    // The order is part of the result: it decides which rows are paged or kept per key.
    public bool KeepsOrder => IsPaged || DistinctOn is not null;

    // The sources are written last, the later ones first: what the statement reads of
    // them, the positions of the rows of VALUES, is then known, also to a lateral
    // source that reads an earlier one.
    public override void Render(SqlWriter writer)
    {
        Render(writer, false);
    }

    // PostgreSQL selects no column only without DISTINCT and DISTINCT ON, and the
    // sides of a set operation select as many columns: a query without columns
    // selects a constant there, which is the same on every row and on every side,
    // so it keeps the rows they keep.
    public void Render(SqlWriter writer, bool side)
    {
        foreach (string alias in Aliases)
        {
            writer.Declare(alias);
        }
        SqlWriter rows = writer.Part();
        Filtered(rows);
        _ = writer.Append(Distinct ? "SELECT DISTINCT " : "SELECT ");
        if (DistinctOn is not null)
        {
            _ = writer
                .Append("DISTINCT ON (")
                .Join(DistinctOn, key => writer.Render(key, SqlMode.Value))
                .Append(") ");
        }
        List<ProjectionColumn> columns = [.. Shape.Columns(), .. Hidden];
        SqlWriter.Distinguish(columns.Select(column => column.Name).OfType<string>());
        _ =
            columns.Count == 0 && (side || Distinct || DistinctOn is not null)
                ? writer.Append("1")
                : writer.Join(columns, column => column.Render(writer));
        Stack<SqlWriter> joins = [];
        foreach (SqlJoin join in Joins.AsEnumerable().Reverse())
        {
            SqlWriter joined = writer.Part();
            join.Render(joined);
            joins.Push(joined);
        }
        if (From is not null)
        {
            _ = writer.Append(" FROM ");
            From.Render(writer);
        }
        foreach (SqlWriter joined in joins)
        {
            _ = writer.Append(joined);
        }
        _ = writer.Append(rows);
    }

    // WHERE and what follows it.
    private void Filtered(SqlWriter writer)
    {
        if (Where is not null)
        {
            _ = writer.Append(" WHERE ").Render(Where, SqlMode.Predicate);
        }
        if (GroupBy is not null)
        {
            _ = writer
                .Append(" GROUP BY ")
                .Join(GroupBy, key => writer.Render(key, SqlMode.Value));
        }
        if (Having is not null)
        {
            _ = writer.Append(" HAVING ").Render(Having, SqlMode.Predicate);
        }
        if (Orderings.Count > 0)
        {
            _ = writer
                .Append(" ORDER BY ")
                .Join(Orderings, ordering => ordering.Render(writer));
        }
        if (Limit is not null)
        {
            _ = writer.Append(" LIMIT " + Limit);
        }
        if (Bound is not null)
        {
            _ = writer.Append(" LIMIT ").Render(Bound, SqlMode.Value);
        }
        if (Offset is not null)
        {
            _ = writer.Append(" OFFSET " + Offset);
        }
    }
}
