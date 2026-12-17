namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// A DateTime given the kind Unspecified, DateTime.SpecifyKind: the timestamp it is,
// whose ticks stay as they are, read as it is written whatever kind it had.
internal sealed class SqlUnkinded(SqlExpression operand) : SqlExpression(operand.Type)
{
    public override IEnumerable<SqlExpression> Operands => [Operand];

    public SqlExpression Operand { get; } = operand;

    public override bool Nullable => Operand.Nullable;

    public override bool IsCompound(SqlMode mode)
    {
        return Operand.IsCompound(mode);
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        Operand.Render(writer, mode);
    }
}
