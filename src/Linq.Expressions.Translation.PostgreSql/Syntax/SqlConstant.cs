namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlConstant(object? value, Type type) : SqlExpression(type)
{
    public override bool Nullable => Value is null;

    public object? Value { get; } = value;

    public override SqlKind TimeKind =>
        Value is DateTime { Kind: DateTimeKind.Utc } ? SqlKind.Utc : SqlKind.Unspecified;

    public override TimeSpan? Offset =>
        Value is DateTimeOffset moment ? moment.Offset : null;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer.Append(SqlLiteral.Render(Value));
    }
}
