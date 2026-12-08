using System.Globalization;
using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The unsigned integers against the types that hold them. A uint is a bigint and a
// ulong a numeric, which have more values than they do, so the arithmetic that
// leaves the 32 or the 64 bits goes on in PostgreSQL where C# wraps around, or
// throws when it is checked: a sum, a difference, a product, a shift to the left
// and a complement are taken back into the bits, and a checked one fails outside
// them. A numeric keeps the fraction of a quotient and has no bits at all: a ulong
// is divided with DIV, and its bits are those of the bigint of the same 64 bits.
internal sealed partial class Translator
{
    private const string Overflow = "Arithmetic operation resulted in an overflow.";

    // 2^64, where a ulong wraps around, and 2^63, the bit that is the sign of a
    // bigint.
    private const string Modulus = "18446744073709551616";

    private const string SignBit = "9223372036854775808";

    private static readonly SqlConstant Bits = new((long)uint.MaxValue, typeof(long));

    private static bool IsUnsigned(Type type)
    {
        return IsWide(type) || ScalarTypes.Underlying(type) == typeof(uint);
    }

    private static bool IsWide(Type type)
    {
        return ScalarTypes.Underlying(type) == typeof(ulong);
    }

    // An operation of unsigned integers as C# computes it.
    private static SqlExpression Wrapped(ExpressionType node, SqlBinary operation)
    {
        bool wide = IsWide(operation.Type);
        return node is ExpressionType.AddChecked or ExpressionType.MultiplyChecked
                ? Confined(operation, Compare(">", operation, Greatest(wide)))
            : node == ExpressionType.SubtractChecked
                ? Confined(operation, Compare("<", operation, Integer(0)))
            : wide ? Wide(node, operation)
            : node == ExpressionType.Multiply && !IsSmall(operation) ? Product(operation)
            : node
                is ExpressionType.Add
                    or ExpressionType.Subtract
                    or ExpressionType.Multiply
                    or ExpressionType.LeftShift
                ? new SqlBinary(
                    "&",
                    SqlBinaryKind.Arithmetic,
                    operation,
                    Bits,
                    operation.Type,
                    operation.Nullable
                )
            : operation;
    }

    // A ulong, a numeric: taken back under 2^64, divided and shifted right without
    // a fraction, and its bits combined as those of the bigint of the same bits.
    private static SqlExpression Wide(ExpressionType node, SqlBinary operation)
    {
        return node is ExpressionType.Add or ExpressionType.Multiply ? Bounded(operation)
            : node == ExpressionType.Subtract
                ? Bounded(Calculate("+", operation, Number(Modulus, operation.Type)))
            : node == ExpressionType.Divide
                ? Function("DIV", operation, operation.Left, operation.Right)
            : node == ExpressionType.RightShift
                ? Function("DIV", operation, operation.Left, Power(operation.Right))
            : node
                is ExpressionType.And
                    or ExpressionType.Or
                    or ExpressionType.ExclusiveOr
                    or ExpressionType.LeftShift
                ? Unsigned64(
                    new SqlBinary(
                        operation.Symbol,
                        SqlBinaryKind.Arithmetic,
                        Signed64(operation.Left),
                        node == ExpressionType.LeftShift
                            ? operation.Right
                            : Signed64(operation.Right),
                        typeof(long),
                        operation.Nullable
                    ),
                    operation.Type
                )
            : operation;
    }

    // The product of two uint values may pass the range of a bigint: it is taken
    // as a numeric.
    private static SqlCast Product(SqlBinary operation)
    {
        return new SqlCast(
            new SqlFunction(
                "MOD",
                [
                    new SqlBinary(
                        "*",
                        SqlBinaryKind.Arithmetic,
                        new SqlCast(operation.Left, "numeric", typeof(decimal)),
                        operation.Right,
                        typeof(decimal),
                        operation.Nullable
                    ),
                    new SqlConstant(uint.MaxValue + 1L, typeof(long)),
                ],
                typeof(decimal),
                operation.Nullable
            ),
            "bigint",
            operation.Type
        );
    }

    // ~x of an unsigned integer is what x lacks to the greatest of them.
    private static SqlBinary Complement(SqlExpression value, Type type)
    {
        return new SqlBinary(
            "-",
            SqlBinaryKind.Arithmetic,
            Greatest(IsWide(type)),
            value,
            type,
            value.Nullable
        );
    }

    private static SqlExpression Greatest(bool wide)
    {
        return wide ? Number("18446744073709551615", typeof(ulong)) : Bits;
    }

    // A whole number past a bigint, which is a numeric as it is written.
    private static SqlFragment Number(string digits, Type type)
    {
        return new SqlFragment(digits, type);
    }

    // The product of two uint values is below 2^63, all a bigint holds, when one of
    // them is a constant below 2^31; any other is computed as a numeric.
    private static bool IsSmall(SqlBinary product)
    {
        return new[] { product.Left, product.Right }.Any(factor =>
            factor is SqlConstant { Value: <= (uint)int.MaxValue }
        );
    }

    // A checked operation fails where it leaves its type, as C# throws, with the
    // message of the OverflowException; a NULL one is NULL.
    private static SqlCase Confined(SqlBinary operation, SqlExpression outside)
    {
        return new SqlCase(
            [
                new SqlWhen(
                    outside,
                    Failure(
                        Overflow,
                        IsWide(operation.Type) ? "numeric" : "bigint",
                        operation.Type
                    )
                ),
            ],
            operation,
            operation.Type
        );
    }

    // A value no row can have: a message cast to a type that does not read it, so
    // that the statement fails with the message when a row reaches the value. The
    // message is read through a subquery, as the planner would fold the cast of a
    // constant and fail the statement before any row.
    private static SqlCast Failure(string message, string target, Type type)
    {
        return new SqlCast(
            new SqlFragment(
                "(SELECT " + SqlLiteral.Render(message) + ")",
                typeof(string)
            ),
            target,
            type
        );
    }

    // A ulong in its 64 bits again: the remainder of 2^64, which a sum, a product
    // and a difference lifted by 2^64 are never below.
    private static SqlFunction Bounded(SqlBinary value)
    {
        return Function("MOD", value, value, Number(Modulus, value.Type));
    }

    private static SqlFunction Function(
        string name,
        SqlBinary operation,
        SqlExpression first,
        SqlExpression second
    )
    {
        return new SqlFunction(name, [first, second], operation.Type, operation.Nullable);
    }

    // 2 to the count of a shift, exact in numeric.
    private static SqlExpression Power(SqlExpression count)
    {
        return count is SqlConstant { Value: int bits }
            ? Number((1UL << bits).ToString(CultureInfo.InvariantCulture), typeof(ulong))
            : new SqlFunction(
                "POWER",
                [new SqlCast(Integer(2), "numeric", typeof(decimal)), count],
                typeof(ulong),
                count.Nullable
            );
    }

    // The bigint of the 64 bits of a ulong: the value itself below 2^63, and 2^64
    // less from there on, where the sign bit is set.
    private static SqlExpression Signed64(SqlExpression value)
    {
        return value is SqlConstant { Value: ulong number }
            ? new SqlConstant(unchecked((long)number), typeof(long))
            : new SqlCast(
                Calculate(
                    "-",
                    new SqlFunction(
                        "MOD",
                        [
                            Calculate("+", value, Number(SignBit, value.Type)),
                            Number(Modulus, value.Type),
                        ],
                        value.Type,
                        value.Nullable
                    ),
                    Number(SignBit, value.Type)
                ),
                "bigint",
                typeof(long)
            );
    }

    // The ulong of the 64 bits of a bigint: a negative one is 2^64 more.
    private static SqlFunction Unsigned64(SqlBinary bits, Type type)
    {
        return new SqlFunction(
            "MOD",
            [
                Calculate("+", new SqlCast(bits, "numeric", type), Number(Modulus, type)),
                Number(Modulus, type),
            ],
            type,
            bits.Nullable
        );
    }
}
