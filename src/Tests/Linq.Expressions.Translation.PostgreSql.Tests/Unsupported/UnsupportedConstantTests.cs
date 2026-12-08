using System.Numerics;
using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Unsupported;

// A constant of a type that has no PostgreSQL literal is rejected by its type,
// whether it is projected or compared.
public sealed record UnsupportedConstantTests
{
    public static TheoryData<Expression<Func<Order, bool>>, string> Constants()
    {
        Int128 wide = 5;
        UInt128 unsigned = 5;
        BigInteger big = 5;
        Half half = (Half)1.5;
        Version version = new(1, 2);
        Rune rune = new('a');
        StringBuilder builder = new("text");
        List<int> list = [1, 2];
        KeyValuePair<int, string> pair = new(1, "a");
        return new TheoryData<Expression<Func<Order, bool>>, string>
        {
            { o => o.Id < wide, "Int128" },
            { o => (UInt128)o.Id < unsigned, "UInt128" },
            { o => o.Id < big, "BigInteger" },
            { o => (Half)o.Weight < half, "Half" },
            { o => version.Equals(o.Number), "Version" },
            { o => rune.Equals(o.Number), "Rune" },
            { o => builder.Equals((object)o.Number), "StringBuilder" },
            { o => list.Equals(o.Tags), "List`1" },
            { o => pair.Equals(o.Number), "KeyValuePair`2" },
        };
    }

    [Theory]
    [MemberData(nameof(Constants))]
    public void RejectsComparedConstantWithoutLiteral(
        Expression<Func<Order, bool>> predicate,
        string type
    )
    {
        Expression query = Orders.Where(predicate).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Equal(
            $"Constants of type '{type}' cannot be rendered as SQL literals.",
            exception.Message
        );
    }

    [Fact]
    public void RejectsProjectedConstantWithoutLiteral()
    {
        Version version = new(1, 2);
        Expression query = Orders.Select(o => new { o.Id, Value = version }).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Equal(
            "Constants of type 'Version' cannot be rendered as SQL literals.",
            exception.Message
        );
    }

    // What the client computes from such a constant is a constant of its own type.
    [Fact]
    public void ReadsWhatIsComputedFromSuchAConstant()
    {
        Half half = (Half)1.5;
        StringBuilder builder = new("A-001");
        KeyValuePair<int, string> pair = new(1, "a");

        Expression query = Orders
            .Where(o => o.Weight < (double)half && o.Number == builder.ToString())
            .Select(o => new
            {
                o.Id,
                pair.Key,
                pair.Value,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", 1 AS "Key", 'a' AS "Value"
                FROM "Order" AS t0
                WHERE (t0."Weight" < 1.5) AND (t0."Number" = 'A-001')
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
