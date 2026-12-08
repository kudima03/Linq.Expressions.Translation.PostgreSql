namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A nullable floating-point value read as its value (Nullable<T>.Value or a cast)
// may be NaN when what it reads may be: a comparison PostgreSQL would decide by NaN
// being the greatest is guarded for a column or an aggregate of one, and not for a
// number converted from an integer, which is never NaN.
public sealed record RequiredFloatingTests
{
    [Fact]
    public void GuardsRequiredValueThatMayBeNaN()
    {
        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                g.Key,
                Above = g.Max(x => (double?)x.Weight)!.Value > 1.5,
                Below = 1.5 < g.Min(x => (double?)x.Weight)!.Value,
                Equal = g.Max(x => (double?)x.Weight)!.Value == g.Min(x => x.Weight),
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."CustomerId" AS "Key", (-MIN(-t0."Weight") > 1.5) AND (-MIN(-t0."Weight") <> 'NaN') AS "Above", (1.5 < -MAX(-t0."Weight")) AND (-MAX(-t0."Weight") <> 'NaN') AS "Below", (-MIN(-t0."Weight") = -MAX(-t0."Weight")) AND (-MIN(-t0."Weight") <> 'NaN') AS "Equal"
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void LeavesRequiredValueConvertedFromAnIntegerUnguarded()
    {
        Expression query = Orders
            .Select(o => new
            {
                o.Id,
                Above = ((double?)o.Priority)!.Value > o.Weight,
                Below = o.Weight < o.Priority!.Value,
                Guarded = ((double?)o.Priority)!.Value < o.Weight,
                Equal = ((double?)o.Priority)!.Value == o.Weight,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", CAST(t0."Priority" AS double precision) > t0."Weight" AS "Above", t0."Weight" < CAST(t0."Priority" AS double precision) AS "Below", (CAST(t0."Priority" AS double precision) < t0."Weight") AND (t0."Weight" <> 'NaN') AS "Guarded", CAST(t0."Priority" AS double precision) = t0."Weight" AS "Equal"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
