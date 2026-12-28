namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

[Collection(SharedDatabase.Name)]
public sealed class NumericSemanticsTests(Database database)
{
    [Fact]
    public void RoundsDecimalsHalfToEven()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Whole = Math.Round(o.Total),
                    Cents = Math.Round(o.Total, 2),
                    Tenths = Math.Round(o.Total, 1),
                    Discount = Math.Round(o.Discount ?? 0m, 2),
                })
        );
    }

    // Every half at every number of digits a decimal has, next to its neighbours and
    // of either sign, and the same digits as a bigint narrowed to an integer.
    [Fact]
    public void RoundsDecimalsToComputedDigits()
    {
        (decimal Value, int Digits, long Wide)[] rows =
        [
            .. Enumerable
                .Range(0, 28)
                .SelectMany(digits =>
                    new[]
                    {
                        0.5m,
                        1.5m,
                        2.5m,
                        2.4m,
                        2.6m,
                        3m,
                        -0.5m,
                        -1.5m,
                        -2.5m,
                    }.Select(value => (Scaled(value, digits), digits, (long)digits))
                ),
            (7922816251426433759354395033.5m, 0, 0L),
            (0.0000000000000000000000000001m, 28, 29L),
        ];

        database.AssertSameRows(
            rows.AsQueryable()
                .Select(r => new
                {
                    r.Digits,
                    Even = Math.Round(r.Value, r.Digits),
                    Away = Math.Round(r.Value, r.Digits, MidpointRounding.AwayFromZero),
                    Narrowed = Math.Round(r.Value, (int)Math.Min(r.Wide, 28L)),
                })
        );
    }

    // The digits asked for and those before the point are more than a decimal has.
    [Fact]
    public void RoundsLargeDecimalsToComputedDigits()
    {
        (decimal Value, int Digits, long Wide)[] rows =
        [
            (79228162514264337593543950335m, 28, long.MaxValue),
            (-12345678901234567890.12345678m, 28, 29L),
            (12345678901234567890.12345675m, 7, 7L),
        ];

        database.AssertSameRows(
            rows.AsQueryable()
                .Select(r => new
                {
                    r.Digits,
                    Even = Math.Round(r.Value, r.Digits),
                    Narrowed = Math.Round(r.Value, (int)Math.Min(r.Wide, 28L)),
                })
        );
    }

    private static decimal Scaled(decimal value, int digits)
    {
        for (int index = 0; index < digits; index++)
        {
            value /= 10m;
        }
        return value;
    }

    [Fact]
    public void RoundsDecimalsAwayFromZero()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Whole = Math.Round(o.Total, MidpointRounding.AwayFromZero),
                    Cents = Math.Round(o.Total, 2, MidpointRounding.AwayFromZero),
                    Tenths = Math.Round(o.Total, 1, MidpointRounding.AwayFromZero),
                })
        );
    }

    [Fact]
    public void RoundsDoublesHalfToEvenAndAwayFromZero()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => double.IsFinite(o.Weight))
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Even = Math.Round(o.Weight),
                    Away = Math.Round(o.Weight, MidpointRounding.AwayFromZero),
                    Tenths = Math.Round(o.Weight, 1),
                    AwayTenths = Math.Round(o.Weight, 1, MidpointRounding.AwayFromZero),
                })
        );
    }

    [Fact]
    public void DividesNegativeIntegersTowardZero()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Quotient = o.Points / 7,
                    Remainder = o.Points % 7,
                    Negated = -o.Quantity / 4,
                    NegatedRemainder = -o.Quantity % 4,
                    Fraction = o.Total % 1,
                })
        );
    }
}
