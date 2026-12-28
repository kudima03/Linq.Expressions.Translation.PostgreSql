using Linq.Expressions.Translation.PostgreSql.Mapping;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlCast(SqlExpression operand, string target, Type type)
    : SqlExpression(type)
{
    public override IEnumerable<SqlExpression> Operands => [Operand];

    public SqlExpression Operand { get; } = operand;

    public override bool Nullable => Operand.Nullable;

    // A number read from a text, or converted from a floating-point one, has as many
    // places as it is written with. A fragment is the text of a failure.
    public override SqlPlaces Places =>
        Operand.Type == typeof(string) && Operand is not SqlFragment
            ? SqlPlaces.Unbounded
            : ScalarTypes.Underlying(Operand.Type) switch
            {
                Type type when type == typeof(decimal) => Operand.Places,
                Type type when type == typeof(double) || type == typeof(float) =>
                    SqlPlaces.Unbounded,
                _ => SqlPlaces.Whole,
            };

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer.Append("CAST(").Cast(Operand).Append(" AS " + target + ")");
    }
}
