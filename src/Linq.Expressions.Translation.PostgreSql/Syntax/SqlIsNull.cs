namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlIsNull(SqlExpression operand, bool negated)
    : SqlExpression(typeof(bool))
{
    public override IEnumerable<SqlExpression> Operands => [Operand];

    public SqlExpression Operand { get; } = operand;

    public bool Negated { get; } = negated;

    public override bool IsCompound(SqlMode mode)
    {
        return true;
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer
            .Operand(Operand, SqlMode.Value)
            .Append(Negated ? " IS NOT NULL" : " IS NULL");
    }
}
