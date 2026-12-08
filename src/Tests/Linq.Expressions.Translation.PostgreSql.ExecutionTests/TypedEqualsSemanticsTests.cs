#pragma warning disable CS1718 // a value compared with itself is the subject

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// Equals of values of two types is false whatever the values, and only two nulls are
// equal; a Guid.NewGuid() read twice is one value.
[Collection(SharedDatabase.Name)]
public sealed class TypedEqualsSemanticsTests(Database database)
{
    [Fact]
    public void ComparesValuesOfTwoTypesAsUnequal()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Boxed = ((long)o.Quantity).Equals((object)o.Quantity),
                    Static = Equals((long)o.Quantity, o.Quantity),
                    Constant = o.Points.Equals((object)5),
                    Nulls = Equals(o.Priority, o.IsGift),
                    Mixed = Equals(o.Priority, o.IsPaid),
                    Widened = o.Points.Equals(o.Quantity + 1),
                    Same = Equals(o.Priority, o.Quantity),
                })
        );
    }

    [Fact]
    public void FiltersByEqualsOfValuesOfTwoTypes()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => Equals(o.Priority, o.IsGift))
                .OrderBy(o => o.Id)
                .Select(o => o.Id)
        );
    }

    [Fact]
    public void ReadsACreatedGuidTwiceAsTheSameGuid()
    {
        database.AssertSameSequence(
            Orders
                .Select(o => new { o.Id, Created = Guid.NewGuid() })
                .Select(x => new { x.Id, Same = x.Created == x.Created })
                .OrderBy(x => x.Id)
        );
    }
}
