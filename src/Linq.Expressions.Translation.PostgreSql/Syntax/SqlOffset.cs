namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// An instant that is a DateTimeOffset of a known offset, which a timestamptz does
// not keep. It renders as the instant it is, and its parts are read at the offset.
internal sealed class SqlOffset(SqlExpression operand, TimeSpan offset)
    : SqlExpression(operand.Type)
{
    public override IEnumerable<SqlExpression> Operands => [operand];

    public override bool Nullable => operand.Nullable;

    public override TimeSpan? Offset => offset;

    public override bool IsCompound(SqlMode mode)
    {
        return operand.IsCompound(mode);
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        operand.Render(writer, mode);
    }
}
