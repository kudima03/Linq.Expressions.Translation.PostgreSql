namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A uint is a bigint and a ulong a numeric(20), which do not wrap around: a sum, a
// difference, a product, a left shift and a complement are taken back into the bits
// of the type, a checked one fails outside them, a ulong is divided without a
// fraction and its bits are combined as those of a bigint.
public sealed record UnsignedArithmeticTests
{
    [Fact]
    public void WrapsDifferenceOfUInt()
    {
        Expression query = Counters.Select(c => c.Hits - 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" - 1) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsSumOfUInt()
    {
        Expression query = Counters.Select(c => c.Hits + 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" + 1) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsProductOfUIntAndSmallConstant()
    {
        Expression query = Counters.Select(c => c.Hits * 2).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" * 2) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The product of two uint values may pass the range of a bigint.
    [Fact]
    public void WrapsProductOfUIntColumns()
    {
        Expression query = Counters.Select(c => c.Hits * c.Hits).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(MOD(CAST(t0."Hits" AS numeric) * t0."Hits", 4294967296) AS bigint)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsProductOfUIntAndLargeConstant()
    {
        Expression query = Counters.Select(c => c.Hits * 3_000_000_000).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(MOD(CAST(t0."Hits" AS numeric) * 3000000000, 4294967296) AS bigint)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsNestedArithmeticOfUInt()
    {
        Expression query = Counters.Select(c => (c.Hits - 1) * 2).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (((t0."Hits" - 1) & 4294967295) * 2) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsDifferenceOfNullableUInt()
    {
        Expression query = Counters.Select(c => c.Limit - 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Limit" - 1) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByWrappedDifferenceOfUInt()
    {
        Expression query = Counters
            .Where(c => c.Hits - 1 > 5)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Counter" AS t0
                WHERE ((t0."Hits" - 1) & 4294967295) > 5
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComplementsUIntWithin32Bits()
    {
        Expression query = Counters.Select(c => ~c.Hits).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT 4294967295 - t0."Hits"
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsUIntLeftWithin32Bits()
    {
        Expression query = Counters.Select(c => c.Hits << 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" << 1) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsUIntLeftByColumnWithin32Bits()
    {
        Expression query = Counters.Select(c => c.Hits << c.Shift).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" << (t0."Shift" & 31)) & 4294967295
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsUIntRight()
    {
        Expression query = Counters.Select(c => c.Hits >> 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Hits" >> 1
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DividesUInt()
    {
        Expression query = Counters.Select(c => c.Hits / 2).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Hits" / 2
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesBitsOfUInt()
    {
        Expression query = Counters.Select(c => (c.Hits & 6) | (c.Hits ^ 3)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Hits" & 6) | (t0."Hits" # 3)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedDifferenceOfUIntBelowZero()
    {
        Expression query = Counters.Select(c => checked(c.Hits - 1)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Hits" - 1) < 0 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS bigint) ELSE t0."Hits" - 1 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedSumOfUIntPastItsBits()
    {
        Expression query = Counters.Select(c => checked(c.Hits + 1)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Hits" + 1) > 4294967295 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS bigint) ELSE t0."Hits" + 1 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedProductOfUIntPastItsBits()
    {
        Expression query = Counters.Select(c => checked(c.Hits * 2)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Hits" * 2) > 4294967295 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS bigint) ELSE t0."Hits" * 2 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsSumOfULong()
    {
        Expression query = Counters.Select(c => c.Bytes + 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(t0."Bytes" + 1, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsDifferenceOfULong()
    {
        Expression query = Counters.Select(c => c.Bytes - 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD((t0."Bytes" - 1) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsProductOfULong()
    {
        Expression query = Counters.Select(c => c.Bytes * 3).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(t0."Bytes" * 3, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void WrapsSumOfNullableULong()
    {
        Expression query = Counters.Select(c => c.Quota + c.Bytes).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(t0."Quota" + t0."Bytes", 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DividesULongWithoutFraction()
    {
        Expression query = Counters.Select(c => c.Bytes / 2).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DIV(t0."Bytes", 2)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByQuotientOfULong()
    {
        Expression query = Counters
            .Where(c => c.Bytes / 2 == 3)
            .Select(c => c.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Counter" AS t0
                WHERE DIV(t0."Bytes", 2) = 3
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesRemainderOfULong()
    {
        Expression query = Counters.Select(c => c.Bytes % 3).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Bytes" % 3
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesBitsOfULongByAnd()
    {
        Expression query = Counters.Select(c => c.Bytes & 6).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) & 6 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesBitsOfULongByOr()
    {
        Expression query = Counters.Select(c => c.Bytes | 6).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) | 6 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesBitsOfULongByExclusiveOr()
    {
        Expression query = Counters.Select(c => c.Bytes ^ 6).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) # 6 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CombinesBitsOfULongColumns()
    {
        Expression query = Counters.Select(c => c.Bytes & c.Quota).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) & CAST(MOD(t0."Quota" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A constant with the bit that is the sign of a bigint is the bigint of the same bits.
    [Fact]
    public void CombinesBitsOfULongAndConstantPastSignBit()
    {
        Expression query = Counters
            .Select(c => c.Bytes & 0x8000_0000_0000_0001)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) & -9223372036854775807 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComplementsULongWithin64Bits()
    {
        Expression query = Counters.Select(c => ~c.Bytes).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT 18446744073709551615 - t0."Bytes"
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsULongRight()
    {
        Expression query = Counters.Select(c => c.Bytes >> 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DIV(t0."Bytes", 2)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsULongRightByColumn()
    {
        Expression query = Counters.Select(c => c.Bytes >> c.Shift).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT DIV(t0."Bytes", POWER(CAST(2 AS numeric), t0."Shift" & 63))
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsULongLeftWithin64Bits()
    {
        Expression query = Counters.Select(c => c.Bytes << 1).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) << 1 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The count of a ulong shift is masked with 63, as that of a long is.
    [Fact]
    public void ShiftsULongLeftByMoreThan31Bits()
    {
        Expression query = Counters.Select(c => c.Bytes << 40).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) << 40 AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ShiftsULongLeftByColumn()
    {
        Expression query = Counters.Select(c => c.Bytes << c.Shift).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT MOD(CAST(CAST(MOD(t0."Bytes" + 9223372036854775808, 18446744073709551616) - 9223372036854775808 AS bigint) << (t0."Shift" & 63) AS numeric) + 18446744073709551616, 18446744073709551616)
                FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedSumOfULongPastItsBits()
    {
        Expression query = Counters.Select(c => checked(c.Bytes + 1)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Bytes" + 1) > 18446744073709551615 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS numeric) ELSE t0."Bytes" + 1 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedDifferenceOfULongBelowZero()
    {
        Expression query = Counters.Select(c => checked(c.Bytes - 1)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Bytes" - 1) < 0 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS numeric) ELSE t0."Bytes" - 1 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnCheckedProductOfULongPastItsBits()
    {
        Expression query = Counters.Select(c => checked(c.Bytes * 3)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Bytes" * 3) > 18446744073709551615 THEN CAST((SELECT 'Arithmetic operation resulted in an overflow.') AS numeric) ELSE t0."Bytes" * 3 END FROM "Counter" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
