namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// Equals of values of two types is false in .NET, whatever the values: only two
// nulls are equal.
public sealed record TypedEqualsTests
{
    [Fact]
    public void ComparesLongAndBoxedIntAsUnequal()
    {
        Expression query = Orders
            .Select(o => o.Points.Equals((object)o.Quantity))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT FALSE
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesLongAndIntByObjectEqualsAsUnequal()
    {
        Expression query = Orders.Select(o => Equals(o.Points, o.Quantity)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT FALSE
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesLongAndBoxedConstantIntAsUnequal()
    {
        Expression query = Orders.Select(o => o.Points.Equals((object)5)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT FALSE
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesNullableValuesOfTwoTypesAsEqualWhenBothAreNull()
    {
        Expression query = Orders.Select(o => Equals(o.Priority, o.IsGift)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (t0."Priority" IS NULL) AND (t0."IsGift" IS NULL)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesNullableAndRequiredValuesOfTwoTypesAsUnequal()
    {
        Expression query = Orders.Select(o => Equals(o.Priority, o.IsPaid)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT FALSE
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FiltersByEqualsOfValuesOfTwoTypes()
    {
        Expression query = Orders
            .Where(o => !Equals(o.Priority, o.IsGift))
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE NOT ((t0."Priority" IS NULL) AND (t0."IsGift" IS NULL))
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The compiler widens the int: both values are long.
    [Fact]
    public void ComparesLongAndWidenedIntByValue()
    {
        Expression query = Orders.Select(o => o.Points.Equals(o.Quantity)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Points" = CAST(t0."Quantity" AS bigint)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ComparesNullableAndRequiredValuesOfOneType()
    {
        Expression query = Orders.Select(o => Equals(o.Priority, o.Quantity)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Priority" IS NOT DISTINCT FROM t0."Quantity" FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
