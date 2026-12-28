namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// A function of numeric correctly rounded to 28 digits (Numerics writes it). It reads
// its operands many times, so they are named: the columns x and y of a one-row
// subquery v, which OFFSET 0 keeps PostgreSQL from pulling up into every place that
// reads them.
internal sealed class SqlNumeric(
    string function,
    IReadOnlyList<SqlExpression> operands,
    SqlExpression overflow,
    SqlExpression undecided,
    Type type
) : SqlExpression(type)
{
    private static readonly string[] Names = ["x", "y"];

    public override IEnumerable<SqlExpression> Operands => operands;

    public override bool Nullable => operands.Any(operand => operand.Nullable);

    // It has every place a System.Decimal holds, so what is computed of it has more.
    public override SqlPlaces Places => SqlPlaces.Full;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        string failure = writer.Part().Render(overflow, SqlMode.Value).ToString();
        string unknown = writer.Part().Render(undecided, SqlMode.Value).ToString();
        _ = writer
            .Append("(SELECT ")
            .Append(new Numerics(operands.Count, failure, unknown).Body(function))
            .Append(" FROM (SELECT ")
            .Join(
                operands.Zip(Names),
                named =>
                    writer
                        .Render(named.First, SqlMode.Value)
                        .Append(" AS " + named.Second)
            )
            .Append(" OFFSET 0) AS v)");
    }
}
