namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlFunction(
    string name,
    IReadOnlyList<SqlExpression> arguments,
    Type type,
    bool nullable
) : SqlExpression(type)
{
    public override IEnumerable<SqlExpression> Operands => arguments;

    public override bool Nullable => nullable;

    // One of the arguments, or the absolute value of one, has its places, and a value
    // rounded to digits as many as them.
    public override SqlPlaces Places =>
        (name, arguments) switch
        {
            ("ROUND" or "TRUNC", [_, SqlConstant { Value: int digits }])
                when digits > 0 => new SqlPlaces(digits, Padded: true),
            ("ROUND" or "TRUNC", [_, not SqlConstant]) => new SqlPlaces(
                SqlPlaces.Most,
                Padded: true
            ),
            ("ROUND" or "TRUNC" or "CEILING" or "FLOOR", _) => SqlPlaces.Whole,
            ("TRIM_SCALE", _) => SqlPlaces.Of(arguments) with { Padded = false },
            _ => Unifying.Contains(name) || name == "ABS"
                ? SqlPlaces.Of(arguments)
                : SqlPlaces.Column,
        };

    public override bool IsLoose =>
        Unifying.Contains(name) && arguments.All(argument => argument.IsLoose);

    // One of the arguments, or the day of a DateTime, is of the kind it was.
    public override SqlKind TimeKind =>
        Unifying.Contains(name) ? KindOf(arguments)
        : name == "DATE_TRUNC" ? KindOf([arguments[^1]])
        : SqlKind.Unspecified;

    // A uuid of its own at every call.
    public override bool IsVolatile => name == "GEN_RANDOM_UUID";

    public SqlFunction(string name, IReadOnlyList<SqlExpression> arguments, Type type)
        : this(name, arguments, type, System.Nullable.GetUnderlyingType(type) is not null)
    { }

    // The functions whose arguments PostgreSQL resolves to one type.
    private static readonly HashSet<string> Unifying = ["COALESCE", "GREATEST", "LEAST"];

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        bool numeric = SqlWriter.IsNumeric(arguments);
        _ = writer
            .Append(name + "(")
            .Join(arguments, argument => writer.Unified(argument, numeric))
            .Append(")");
    }
}
