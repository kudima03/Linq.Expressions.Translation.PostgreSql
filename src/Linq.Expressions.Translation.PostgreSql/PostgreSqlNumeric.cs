namespace Linq.Expressions.Translation.PostgreSql;

// Functions of numeric correctly rounded to 28 significant digits. LINQ has no such
// function (Math.Sqrt, Math.Pow and the like compute with double), and neither has
// PostgreSQL alone: SQRT, EXP, LN and POWER of a numeric give more digits when they
// are asked for them, but promise none of them, and the trigonometric functions are
// of double precision only. Every member marks an expression that yields the exact
// mathematical value rounded once, half away from zero, to 28 significant digits and
// at most 28 decimal places, all of which a System.Decimal holds: never one computed
// in double precision, and never one that may be off in its last digit.
//
// The statement fails, whatever the row, where a value has 29 digits before its point
// or more, where a function is not defined for its argument (the logarithm of 0), and
// where 200 decimal places do not tell the two decimals next to a value apart. The
// arguments are those a System.Decimal holds; the numeric of a sum, a difference or a
// product written as one is read exactly, not rounded to a decimal first, and may have
// more digits, which is what Round is for. A quotient written with / is rounded
// already: Divide rounds the exact one once.
//
// An argument is written once in the SQL, however often the function reads it, as a
// column of a subquery. PostgreSQL computes no window function there: a function of one
// is translated over an earlier Select or Over that projects it. The members exist only
// in expression trees and throw NotSupportedException when called. They need PostgreSQL
// 13 or later.
public static class PostgreSqlNumeric
{
    // The value itself: a sum, a difference, a product or a Sum, computed exactly and
    // rounded once. Round and Divide are what the operators of decimal are, which C#
    // lifts over nullable operands, so they are too: null where an operand is null.
    public static decimal Round(decimal value)
    {
        throw Called(nameof(Round));
    }

    public static decimal? Round(decimal? value)
    {
        throw Called(nameof(Round));
    }

    // The exact quotient, rounded once.
    public static decimal Divide(decimal dividend, decimal divisor)
    {
        throw Called(nameof(Divide));
    }

    public static decimal? Divide(decimal? dividend, decimal? divisor)
    {
        throw Called(nameof(Divide));
    }

    public static decimal Sqrt(decimal value)
    {
        throw Called(nameof(Sqrt));
    }

    // The square root of the exact quotient, which is not rounded before it.
    public static decimal Sqrt(decimal dividend, decimal divisor)
    {
        throw Called(nameof(Sqrt));
    }

    public static decimal Exp(decimal value)
    {
        throw Called(nameof(Exp));
    }

    public static decimal Ln(decimal value)
    {
        throw Called(nameof(Ln));
    }

    public static decimal Log10(decimal value)
    {
        throw Called(nameof(Log10));
    }

    // The logarithm of the value to a base.
    public static decimal Log(decimal value, decimal @base)
    {
        throw Called(nameof(Log));
    }

    // The value raised to the exponent: any value to the exponent 0 is 1, 0 takes no
    // negative exponent and a negative value only a whole one.
    public static decimal Power(decimal value, decimal exponent)
    {
        throw Called(nameof(Power));
    }

    // The angles are in radians.
    public static decimal Sin(decimal value)
    {
        throw Called(nameof(Sin));
    }

    public static decimal Cos(decimal value)
    {
        throw Called(nameof(Cos));
    }

    public static decimal Tan(decimal value)
    {
        throw Called(nameof(Tan));
    }

    public static decimal Asin(decimal value)
    {
        throw Called(nameof(Asin));
    }

    public static decimal Acos(decimal value)
    {
        throw Called(nameof(Acos));
    }

    public static decimal Atan(decimal value)
    {
        throw Called(nameof(Atan));
    }

    // The angle of the point (x, y), above -pi up to pi; the point (0, 0) has none.
    public static decimal Atan2(decimal y, decimal x)
    {
        throw Called(nameof(Atan2));
    }

    private static NotSupportedException Called(string member)
    {
        return Marker.Called($"{nameof(PostgreSqlNumeric)}.{member}");
    }
}
