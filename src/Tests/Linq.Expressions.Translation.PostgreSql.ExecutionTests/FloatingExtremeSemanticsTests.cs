using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// Math.Max and Math.Min are NaN when one of their values is and tell 0 from -0, where
// LEAST ignores a NaN and GREATEST and LEAST return the first of the zeros. Math.Clamp
// throws between inverted bounds, where LEAST(GREATEST(...)) is the upper one. The
// rows have NaN, an infinity and negative numbers; a zero is shown with its sign as
// text, since the numbers compare equal.
[Collection(SharedDatabase.Name)]
public sealed class FloatingExtremeSemanticsTests(Database database)
{
    [Fact]
    public void TakesNaNAsTheExtremeOfANumberAndNaN()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Smaller = Math.Min(o.Weight, double.NaN),
                    Larger = Math.Max(o.Weight, double.NaN),
                    SmallerOfConstant = Math.Min(o.Weight, 1.5),
                    LargerOfConstant = Math.Max(o.Weight, 1.5),
                    SmallerOfComputed = Math.Min(o.Weight, o.Weight * 0),
                    LargerOfComputed = Math.Max(o.Weight * 0, o.Weight),
                })
        );
    }

    [Fact]
    public void TellsTheZerosApart()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Larger = Math.Max(o.Weight * 0, -(o.Weight * 0)).ToString(),
                    LargerReversed = Math.Max(-(o.Weight * 0), o.Weight * 0).ToString(),
                    Smaller = Math.Min(o.Weight * 0, -(o.Weight * 0)).ToString(),
                    SmallerReversed = Math.Min(-(o.Weight * 0), o.Weight * 0).ToString(),
                    LargerOfNegative = Math.Max(o.Weight * 0, -0.0).ToString(),
                    SmallerOfPositive = Math.Min(o.Weight * 0, 0.0).ToString(),
                    Same = Math.Min(o.Weight * 0, o.Weight * 0).ToString(),
                })
        );
    }

    [Fact]
    public void ClampsBetweenBoundsInOrder()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    ToColumn = Math.Clamp(o.Quantity, 1, o.CustomerId),
                    ToConstants = Math.Clamp(o.Quantity, 2, 4),
                    Floating = Math.Clamp(o.Weight, 1.0, 2.0),
                    Unbounded = Math.Clamp(o.Weight, -1.0, double.PositiveInfinity),
                    BelowNaN = Math.Clamp(o.Weight, double.NaN, 1.0),
                    AboveNaN = Math.Clamp(o.Weight, 2.0, double.NaN),
                    Between = Math.Clamp(1.0, o.Weight, o.Weight + 1),
                })
        );
    }

    public static TheoryData<Func<IQueryable<Order>, IQueryable<object>>> Inverted =>
        [
            orders => orders.Select(o => (object)Math.Clamp(o.Quantity, 5, o.CustomerId)),
            orders => orders.Select(o => (object)Math.Clamp(o.Quantity, 10, 5)),
            orders =>
                orders.Select(o => (object)Math.Clamp(o.Weight, o.Weight + 1, o.Weight)),
        ];

    [Theory]
    [MemberData(nameof(Inverted))]
    public void FailsOnAClampBetweenInvertedBounds(
        Func<IQueryable<Order>, IQueryable<object>> query
    )
    {
        IQueryable<object> failing = query(Orders);

        _ = Assert.Throws<ArgumentException>(() =>
            new EnumerableQuery<object>(InMemory.Rewrite(failing.Expression)).ToList()
        );
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(new PostgreSqlQuery(failing.Expression).TextValue)
        );
        Assert.Contains("Math.Clamp", exception.Message, StringComparison.Ordinal);
    }
}
