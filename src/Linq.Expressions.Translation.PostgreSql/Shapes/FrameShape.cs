using Linq.Expressions.Translation.PostgreSql.Syntax;
using Linq.Expressions.Translation.PostgreSql.Translation;

namespace Linq.Expressions.Translation.PostgreSql.Shapes;

// The rows of a window's frame (PostgreSqlWindow<TSource>.Rows), after the Where
// (FILTER) and Select of the aggregate that reads them, and sorted by their value.
internal sealed class FrameShape(
    WindowShape window,
    Shape element,
    SqlExpression? filter,
    (bool Descending, TextOrder Text)? order = null
) : Shape
{
    public WindowShape Window { get; } = window;

    public Shape Element { get; } = element;

    public SqlExpression? Filter { get; } = filter;

    // The direction the values are sorted in and the order of their text; null while
    // they come in the order of the window.
    public (bool Descending, TextOrder Text)? Order { get; } = order;

    public override void Collect(List<ProjectionColumn> columns, string? path)
    {
        throw WindowShape.Rejected();
    }

    public override Shape Map(
        Func<SqlExpression, string?, SqlExpression> map,
        string? path
    )
    {
        throw WindowShape.Rejected();
    }
}
