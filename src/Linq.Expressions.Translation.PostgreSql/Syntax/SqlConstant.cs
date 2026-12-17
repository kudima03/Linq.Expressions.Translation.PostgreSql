using System.Globalization;
using Linq.Expressions.Translation.PostgreSql.Mapping;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlConstant(object? value, Type type) : SqlExpression(type)
{
    public override bool Nullable => Value is null;

    // An integer literal is an integer up to 32 bits and a bigint up to 64, which a
    // long, a uint (a bigint) or a ulong (a numeric) within them is not; a double is
    // written as a numeric literal.
    public override bool IsLoose =>
        Value is not null
        && ScalarTypes.Underlying(Type) is Type type
        && (
            type == typeof(long) || type == typeof(uint)
                ? Convert.ToInt64(Value, CultureInfo.InvariantCulture)
                    is >= int.MinValue
                        and <= int.MaxValue
            : type == typeof(ulong)
                ? Convert.ToUInt64(Value, CultureInfo.InvariantCulture) <= long.MaxValue
            : type == typeof(double) && SqlLiteral.Digits(Value) is not null
        );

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
