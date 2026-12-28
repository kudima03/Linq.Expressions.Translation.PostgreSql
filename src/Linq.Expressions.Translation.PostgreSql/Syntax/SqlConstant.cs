using System.Globalization;
using Linq.Expressions.Translation.PostgreSql.Mapping;

namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlConstant(object? value, Type type) : SqlExpression(type)
{
    public override bool Nullable => Value is null;

    // A NULL is of no type, which PostgreSQL takes for a text. An integer literal is
    // an integer up to 32 bits and a bigint up to 64, which a long, a uint (a bigint)
    // or a ulong (a numeric) within them is not; a double is written as a numeric
    // literal.
    public override bool IsLoose => Value is null || IsNarrow(Value, Type);

    public object? Value { get; } = value;

    public override SqlKind TimeKind =>
        Value is DateTime { Kind: DateTimeKind.Utc } ? SqlKind.Utc : SqlKind.Unspecified;

    public override SqlPlaces Places =>
        Value is decimal number ? new SqlPlaces(number.Scale) : SqlPlaces.Whole;

    public override TimeSpan? Offset =>
        Value is DateTimeOffset moment ? moment.Offset : null;

    private static bool IsNarrow(object value, Type type)
    {
        Type number = ScalarTypes.Underlying(type);
        return number == typeof(long) || number == typeof(uint)
                ? Convert.ToInt64(value, CultureInfo.InvariantCulture)
                    is >= int.MinValue
                        and <= int.MaxValue
            : number == typeof(ulong)
                ? Convert.ToUInt64(value, CultureInfo.InvariantCulture) <= long.MaxValue
            : number == typeof(double) && SqlLiteral.Digits(value) is not null;
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer.Append(SqlLiteral.Render(Value));
    }
}
