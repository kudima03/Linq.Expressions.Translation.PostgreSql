namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// A numeric rounded to the decimal places of a System.Decimal: 28, less one for
// every digit of the value above 7.9228162514264337593543950335, where 29 digits no
// longer fit the 96 bits. The whole part of the value over a tenth of that bound
// has one digit up to the bound and one more for each power of ten above it. A
// decimal keeps no more places than the value needs, and neither does this; a tie
// is rounded away from zero, where a decimal rounds it to even.
// The rounding reads the value twice, for its digits and for the value they round.
// Named, the value is written once, as the column q of a one-row subquery v that
// the rounding reads; otherwise it is written twice. PostgreSQL pulls a subquery
// without FROM up into the one around it and puts its expression in the place of
// every v.q, which plans a value that holds a subquery twice, and a quotient of
// quotients twice at every level; OFFSET 0 keeps the subquery where it is written.
internal sealed class SqlFitted(SqlExpression value, bool named)
    : SqlExpression(value.Type)
{
    public override IEnumerable<SqlExpression> Operands => [value];

    public override SqlPlaces Places => SqlPlaces.Full;

    public override bool Nullable => value.Nullable;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        if (!named)
        {
            Round(writer, () => writer.Render(value, SqlMode.Value));
            return;
        }
        _ = writer.Append("(SELECT ");
        Round(writer, () => writer.Append("v.q"));
        _ = writer
            .Append(" FROM (SELECT ")
            .Render(value, SqlMode.Value)
            .Append(" AS q OFFSET 0) AS v)");
    }

    private static void Round(SqlWriter writer, Func<SqlWriter> read)
    {
        _ = writer.Append("TRIM_SCALE(ROUND(");
        _ = read().Append(", 29 - LENGTH(CAST(TRUNC(ABS(");
        _ = read().Append(") / 0.79228162514264337593543950335) AS text))))");
    }
}
