using System.Numerics;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests.Infrastructure;

// Round, Divide and Sqrt of PostgreSqlNumeric in memory, exactly, for the queries that
// show where a function may be written; the values of the other functions are those of
// NumericVectors.
public static class NumericReference
{
    private const int Digits = 28;

    public static decimal Round(decimal value)
    {
        return Divide(value, 1m);
    }

    public static decimal? Round(decimal? value)
    {
        return value is null ? null : Round(value.Value);
    }

    public static decimal? Divide(decimal? dividend, decimal? divisor)
    {
        return dividend is null || divisor is null
            ? null
            : Divide(dividend.Value, divisor.Value);
    }

    public static decimal Divide(decimal dividend, decimal divisor)
    {
        (BigInteger numerator, BigInteger denominator) = Ratio(dividend, divisor);
        for (int places = Digits; places >= 0; places--)
        {
            BigInteger units = BigInteger.Pow(10, places);
            BigInteger rounded =
                ((2 * BigInteger.Abs(numerator) * units) + denominator)
                / (2 * denominator);
            if (rounded < BigInteger.Pow(10, Digits))
            {
                return numerator.Sign * (decimal)rounded / (decimal)units;
            }
        }
        throw new OverflowException();
    }

    public static decimal Sqrt(decimal value)
    {
        return Sqrt(value, 1m);
    }

    public static decimal Sqrt(decimal dividend, decimal divisor)
    {
        (BigInteger numerator, BigInteger denominator) = Ratio(dividend, divisor);
        for (int places = Digits; places >= 0; places--)
        {
            BigInteger units = BigInteger.Pow(10, places);
            BigInteger rounded =
                (Root(4 * numerator * units * units / denominator) + 1) / 2;
            if (rounded < BigInteger.Pow(10, Digits))
            {
                return (decimal)rounded / (decimal)units;
            }
        }
        throw new OverflowException();
    }

    // The greatest integer whose square is not above the value.
    private static BigInteger Root(BigInteger value)
    {
        if (value.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }
        BigInteger low = BigInteger.Zero;
        BigInteger high = BigInteger.One << (int)((value.GetBitLength() / 2) + 1);
        while (high - low > 1)
        {
            BigInteger middle = (low + high) / 2;
            (low, high) = middle * middle <= value ? (middle, high) : (low, middle);
        }
        return low;
    }

    private static (BigInteger Numerator, BigInteger Denominator) Ratio(
        decimal dividend,
        decimal divisor
    )
    {
        BigInteger numerator = Whole(dividend) * Whole(divisor).Sign;
        return (numerator, BigInteger.Abs(Whole(divisor)));
    }

    // The value in units of 10^-28.
    private static BigInteger Whole(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger mantissa =
            ((BigInteger)(uint)bits[2] << 64)
            | ((BigInteger)(uint)bits[1] << 32)
            | (uint)bits[0];
        return (value < 0m ? -mantissa : mantissa)
            * BigInteger.Pow(10, Digits - value.Scale);
    }
}
