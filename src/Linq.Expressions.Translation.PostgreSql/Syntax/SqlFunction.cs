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

    // One of the arguments, or the absolute value of one, has its places.
    public override bool IsFitted =>
        (Unifying.Contains(name) || name == "ABS")
        && arguments.Any(argument => argument.IsFitted);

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
