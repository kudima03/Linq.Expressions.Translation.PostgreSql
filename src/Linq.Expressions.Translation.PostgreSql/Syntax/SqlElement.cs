namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// An element of an array by its subscript, counted from 1: NULL where the array has
// none there, and where it is NULL itself, as ARRAY_AGG is over no row. The value is
// what the elements are.
internal sealed class SqlElement(
    SqlExpression array,
    SqlExpression subscript,
    SqlExpression value
) : SqlExpression(value.Type)
{
    public override IEnumerable<SqlExpression> Operands => [array, subscript];

    public override bool Nullable => true;

    public override SqlKind TimeKind => value.TimeKind;

    public override SqlPlaces Places => value.Places;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer
            .Append("(")
            .Render(array, SqlMode.Value)
            .Append(")[")
            .Render(subscript, SqlMode.Value)
            .Append("]");
    }
}
