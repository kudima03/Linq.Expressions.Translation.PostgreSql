namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// Max and Min of new T[n], n times the default of T: the default for a T that has
// one once there is an element, NULL for a nullable or a reference T, and NULL for no
// element, where .NET throws, as an aggregate over no row is.
public sealed record DefaultArrayExtremeTests
{
    [Fact]
    public void TakesTheDefaultOfNumbers()
    {
        Expression query = Orders
            .Select(o => new
            {
                Int = new int[o.Quantity].Max(),
                Long = new long[o.Points].Min(),
                Decimal = new decimal[o.Quantity].Min(),
                Double = new double[o.Quantity].Max(),
                Single = new float[o.Quantity].Max(),
                Byte = new byte[o.Quantity].Max(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Quantity" > 0 THEN 0 ELSE NULL END AS "Int", CASE WHEN t0."Points" > 0 THEN 0 ELSE NULL END AS "Long", CASE WHEN t0."Quantity" > 0 THEN 0. ELSE NULL END AS "Decimal", CASE WHEN t0."Quantity" > 0 THEN 0. ELSE NULL END AS "Double", CASE WHEN t0."Quantity" > 0 THEN CAST(0 AS real) ELSE NULL END AS "Single", CASE WHEN t0."Quantity" > 0 THEN 0 ELSE NULL END AS "Byte"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesTheDefaultOfOtherValues()
    {
        Expression query = Orders
            .Select(o => new
            {
                Flag = new bool[o.Quantity].Max(),
                Moment = new DateTime[o.Quantity].Max(),
                Instant = new DateTimeOffset[o.Quantity].Max(),
                Day = new DateOnly[o.Quantity].Min(),
                Time = new TimeOnly[o.Quantity].Max(),
                Span = new TimeSpan[o.Quantity].Min(),
                Key = new Guid[o.Quantity].Min(),
                Status = new OrderStatus[o.Quantity].Max(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Quantity" > 0 THEN FALSE ELSE NULL END AS "Flag", CASE WHEN t0."Quantity" > 0 THEN TIMESTAMP '0001-01-01 00:00:00' ELSE NULL END AS "Moment", CASE WHEN t0."Quantity" > 0 THEN TIMESTAMPTZ '0001-01-01 00:00:00+00' ELSE NULL END AS "Instant", CASE WHEN t0."Quantity" > 0 THEN DATE '0001-01-01' ELSE NULL END AS "Day", CASE WHEN t0."Quantity" > 0 THEN TIME '00:00:00' ELSE NULL END AS "Time", CASE WHEN t0."Quantity" > 0 THEN INTERVAL 'PT0S' ELSE NULL END AS "Span", CASE WHEN t0."Quantity" > 0 THEN UUID '00000000-0000-0000-0000-000000000000' ELSE NULL END AS "Key", CASE WHEN t0."Quantity" > 0 THEN 0 ELSE NULL END AS "Status"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TakesNullOfNullableAndReferenceElements()
    {
        Expression query = Orders
            .Select(o => new
            {
                Int = new int?[o.Quantity].Max(),
                Decimal = new decimal?[o.Quantity].Min(),
                Text = new string[o.Quantity].Max(),
                Status = new OrderStatus?[o.Quantity].Min(),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT NULL AS "Int", NULL AS "Decimal", NULL AS "Text", NULL AS "Status"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReadsTheLengthFromAnyExpression()
    {
        Expression query = Orders
            .Where(o => new int[o.Priority ?? 1].Max() == 0)
            .Select(o => new int[o.Quantity - 1].Min() + o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN (t0."Quantity" - 1) > 0 THEN 0 ELSE NULL END + t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN COALESCE(t0."Priority", 1) > 0 THEN 0 ELSE NULL END IS NOT DISTINCT
                FROM 0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The default of a char is the NUL character, which a text cannot hold.
    [Fact]
    public void RejectsDefaultOfChar()
    {
        Expression query = Orders.Select(o => new char[o.Quantity].Max()).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains("NUL character", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsSelectorOverDefaults()
    {
        Expression query = Orders
            .Select(o => new int[o.Quantity].Max(x => x + 1))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            "'Enumerable.Max' is not supported",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsComparerOverDefaults()
    {
        Expression query = Orders
            .Select(o => new int[o.Quantity].Max(Comparer<int>.Default))
            .Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            ".Max' is not supported",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void RejectsDefaultsOfElementsThatAreNoValues()
    {
        Expression query = Orders.Select(o => new Customer[o.Quantity].Max()).Expression;

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
        Assert.Contains(
            ".Max' is not supported",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
