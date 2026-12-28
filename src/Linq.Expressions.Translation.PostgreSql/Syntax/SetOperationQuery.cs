using Linq.Expressions.Translation.PostgreSql.Shapes;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SetOperationQuery(
    string operation,
    SqlQuery left,
    SqlQuery right,
    Shape shape
) : SqlQuery(shape)
{
    public string Operation { get; } = operation;

    public SqlQuery Left { get; } = left;

    public SqlQuery Right { get; } = right;

    // A column of the result is nullable when it is nullable on either side.
    public override IReadOnlyList<bool> Nullability()
    {
        return
        [
            .. Left.Nullability()
                .Zip(Right.Nullability(), (first, second) => first || second),
        ];
    }

    // A column is of a kind when it is of that kind on both sides.
    public override IReadOnlyList<SqlKind> Kinds()
    {
        return
        [
            .. Left.Kinds()
                .Zip(
                    Right.Kinds(),
                    (first, second) => first == second ? first : SqlKind.Mixed
                ),
        ];
    }

    // A column has the places of either side.
    public override IReadOnlyList<SqlPlaces> Places()
    {
        return
        [
            .. Left.Places().Zip(Right.Places(), (first, second) => first.Or(second)),
        ];
    }

    public override void Render(SqlWriter writer)
    {
        Operand(
            writer,
            Left,
            Left is SetOperationQuery nested && nested.Operation != Operation
        );
        _ = writer.Append(" " + Operation + " ");
        Operand(writer, Right, Right is SetOperationQuery);
    }

    private static void Operand(SqlWriter writer, SqlQuery query, bool nested)
    {
        bool parenthesized = nested || query is SelectQuery { KeepsOrder: true };
        _ = writer.Append(parenthesized ? "(" : string.Empty);
        if (query is SelectQuery select)
        {
            select.Render(writer, true);
        }
        else
        {
            query.Render(writer);
        }
        _ = writer.Append(parenthesized ? ")" : string.Empty);
    }
}
