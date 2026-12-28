namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// The elements of an array as rows of one column, with their positions beside them
// where the order of the elements is one.
internal sealed class UnnestSource(SqlExpression array, bool ordered, string alias)
    : SqlSource(alias)
{
    public const string Value = "Value";

    public override void Render(SqlWriter writer)
    {
        string[] names = ordered ? [Value, ValuesSource.Position] : [Value];
        _ = writer
            .Append("UNNEST(")
            .Render(array, SqlMode.Value)
            .Append(ordered ? ") WITH ORDINALITY AS " : ") AS ")
            .Append(Alias + " (")
            .Join(names, name => writer.Identifier(name))
            .Append(")");
    }
}
