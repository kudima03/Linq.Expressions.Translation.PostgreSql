using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// A uint is a bigint and a ulong a numeric(20), which do not wrap around, divide with
// a fraction or have bits: the arithmetic of the unsigned types gives the values C#
// gives at their bounds, and a checked operation fails where C# throws.
[Collection(SharedDatabase.Name)]
public sealed class UnsignedArithmeticSemanticsTests(Database database)
{
    [Fact]
    public void WrapsArithmeticOfUInt()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Sum = c.Hits + 1,
                    Difference = c.Hits - 1,
                    Product = c.Hits * 2,
                    Square = c.Hits * c.Hits,
                    Large = c.Hits * 3_000_000_000,
                    Nested = (c.Hits - 1) * 2,
                    Optional = c.Limit - 1,
                })
        );
    }

    [Fact]
    public void FiltersByWrappedArithmeticOfUInt()
    {
        database.AssertSameSequence(
            Counters.Where(c => c.Hits - 1 > 5).OrderBy(c => c.Id).Select(c => c.Id)
        );
        database.AssertSameSequence(
            Counters.Where(c => c.Hits + 1 == 0).OrderBy(c => c.Id).Select(c => c.Id)
        );
    }

    [Fact]
    public void ComplementsAndShiftsUIntIn32Bits()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Complement = ~c.Hits,
                    Left = c.Hits << 1,
                    LeftBy = c.Hits << c.Shift,
                    Right = c.Hits >> 1,
                    RightBy = c.Hits >> c.Shift,
                    Half = c.Hits / 2,
                    Bits = (c.Hits & 6) | (c.Hits ^ 3),
                })
        );
    }

    [Fact]
    public void WrapsArithmeticOfULong()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Sum = c.Bytes + 1,
                    Difference = c.Bytes - 1,
                    Product = c.Bytes * 3,
                    Square = c.Bytes * c.Bytes,
                    Optional = c.Quota + c.Bytes,
                })
        );
    }

    [Fact]
    public void DividesULongWithoutFraction()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Half = c.Bytes / 2,
                    Third = c.Bytes / 3,
                    Remainder = c.Bytes % 3,
                })
        );
        database.AssertSameSequence(
            Counters.Where(c => c.Bytes / 2 == 3).OrderBy(c => c.Id).Select(c => c.Id)
        );
    }

    [Fact]
    public void CombinesBitsOfULong()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    And = c.Bytes & 6,
                    Or = c.Bytes | 6,
                    ExclusiveOr = c.Bytes ^ 6,
                    Columns = c.Bytes & c.Quota,
                    SignBit = c.Bytes & 0x8000_0000_0000_0001,
                    Complement = ~c.Bytes,
                })
        );
    }

    [Fact]
    public void ShiftsULongIn64Bits()
    {
        database.AssertSameSequence(
            Counters
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Right = c.Bytes >> 1,
                    RightBy = c.Bytes >> c.Shift,
                    Left = c.Bytes << 1,
                    Far = c.Bytes << 40,
                    LeftBy = c.Bytes << c.Shift,
                })
        );
    }

    [Fact]
    public void ChecksArithmeticWithinTheBitsOfUnsignedIntegers()
    {
        database.AssertSameSequence(
            Counters
                .Where(c => c.Id == 3 || c.Id == 5)
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Sum = checked(c.Hits + 1),
                    Difference = checked(c.Hits - 1),
                    Product = checked(c.Hits * 2),
                    LongSum = checked(c.Bytes + 1),
                    LongDifference = checked(c.Bytes - 1),
                    LongProduct = checked(c.Bytes * 1),
                })
        );
    }

    public static TheoryData<Func<IQueryable<Counter>, IQueryable<object>>> Overflowing =>
        [
            counters => counters.Select(c => (object)checked(c.Hits - 1)),
            counters => counters.Select(c => (object)checked(c.Hits + 1)),
            counters => counters.Select(c => (object)checked(c.Hits * 2)),
            counters => counters.Select(c => (object)checked(c.Bytes - 1)),
            counters => counters.Select(c => (object)checked(c.Bytes + 1)),
            counters => counters.Select(c => (object)checked(c.Bytes * 3)),
        ];

    [Theory]
    [MemberData(nameof(Overflowing))]
    public void FailsWhereCheckedArithmeticOverflows(
        Func<IQueryable<Counter>, IQueryable<object>> query
    )
    {
        IQueryable<object> failing = query(Counters);

        _ = Assert.Throws<OverflowException>(() =>
            new EnumerableQuery<object>(InMemory.Rewrite(failing.Expression)).ToList()
        );
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(new PostgreSqlQuery(failing.Expression).TextValue)
        );
        Assert.Contains("overflow", exception.Message, StringComparison.Ordinal);
    }
}
