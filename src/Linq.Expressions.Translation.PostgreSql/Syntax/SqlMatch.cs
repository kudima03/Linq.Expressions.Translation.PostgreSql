namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// A value equal to a constant that is not NULL, false where the value is NULL. As a
// filter, where NULL is FALSE, it is the equality, which an index on the value
// serves; as a value it is IS NOT DISTINCT FROM, which is never NULL.
internal sealed class SqlMatch(SqlBinary equal, SqlBinary distinct)
    : SqlExpression(typeof(bool))
{
    public override IEnumerable<SqlExpression> Operands => distinct.Operands;

    public override bool IsCompound(SqlMode mode)
    {
        return true;
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ =
            mode == SqlMode.Predicate
                ? writer.Render(equal, mode)
                : writer.Render(distinct, mode);
    }
}
