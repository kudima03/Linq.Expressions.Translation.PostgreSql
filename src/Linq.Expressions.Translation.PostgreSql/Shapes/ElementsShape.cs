using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Shapes;

// The elements of an array read as rows, and the operators over them: the values of
// a group, or an array computed in a derived table or stored in a column. They are a
// query of their own once an operator reads a value of it.
internal sealed class ElementsShape(
    SqlExpression array,
    Func<string, SqlColumn> element,
    bool ordered,
    IReadOnlyList<MethodCallExpression>? operators = null
) : Shape
{
    public SqlExpression Array { get; } = array;

    // The column of the elements in a source of an alias.
    public Func<string, SqlColumn> Element { get; } = element;

    // Whether the elements come in an order, which breaks ties.
    public bool Ordered { get; } = ordered;

    public IReadOnlyList<MethodCallExpression> Operators { get; } = operators ?? [];

    public ElementsShape Then(MethodCallExpression call)
    {
        return new ElementsShape(Array, Element, Ordered, [.. Operators, call]);
    }

    public override void Collect(List<ProjectionColumn> columns, string? path)
    {
        throw Rejected();
    }

    public override Shape Map(
        Func<SqlExpression, string?, SqlExpression> map,
        string? path
    )
    {
        throw Rejected();
    }

    private static NotSupportedException Rejected()
    {
        return new NotSupportedException(
            "The values of a group grouped again cannot be projected; read one of them, with FirstOrDefault for example."
        );
    }
}
