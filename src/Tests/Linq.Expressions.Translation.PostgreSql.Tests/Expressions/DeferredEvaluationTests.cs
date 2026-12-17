using System.Globalization;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// A captured computation that throws is left to the database where it may not be
// reached: the body of a lambda, the branch of a conditional or the right operand of
// ??, && and ||. One of its constants is a scalar subquery, so that the planner does
// not compute it before any row is read, and the operand of && and || is a branch of
// a CASE, as PostgreSQL promises no order for AND and OR.
public sealed record DeferredEvaluationTests
{
    [Fact]
    public void DefersFailingOperandOfBranchNotTaken()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders.Select(o => o.Id < 0 ? one / zero : o.Total).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v) ELSE t0."Total" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfCoalesce()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders.Select(o => o.Discount ?? (one / zero)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE(t0."Discount", (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfConjunction()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders.Select(o => o.Id < 0 && (one / zero) > 0).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfDisjunction()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders.Select(o => o.Id > 0 || (one / zero) > 0).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" > 0 THEN TRUE ELSE ((SELECT 1) / 0) > 0 END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersOnlyTheFailingOperation()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders
            .Select(o => o.Id < 0 ? (one / zero) + one : o.Total)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v) + 1 AS q OFFSET 0) AS v) ELSE t0."Total" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperationNestedInFailingBranch()
    {
        decimal one = 1m;
        decimal zero = 0m;
        bool flag = true;

        Expression query = Orders
            .Select(o => o.Id < 0 ? (flag ? one / zero : one) : o.Total)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v) ELSE t0."Total" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFirstOperandOfFailingCall()
    {
        string text = "x";

        Expression query = Orders
            .Select(o =>
                o.Id < 0
                    ? long.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture)
                    : o.Points
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN CAST(REGEXP_REPLACE((SELECT 'x'), '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint) ELSE t0."Points" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void EvaluatesOperandsOfBranchThatDoNotFail()
    {
        decimal one = 1m;
        decimal two = 2m;

        Expression query = Orders.Select(o => o.Id < 0 ? one / two : o.Total).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN 0.5 ELSE t0."Total" END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // #183: the body of a lambda is evaluated for each element that reaches it, so
    // an operation on single values that fails there is left to the database too,
    // to fail when a row reaches it.
    [Fact]
    public void DefersFailingOperandOfAPredicate()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders.Where(o => o.Total > one / zero).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t0."CustomerId", t0."Number", t0."Note", t0."Total", t0."Discount", t0."Quantity", t0."Priority", t0."Points", t0."Weight", t0."IsPaid", t0."IsGift", t0."Status", t0."Options", t0."CreatedAt", t0."PaidAt", t0."ShippedOn", t0."DeliveryTime", t0."TrackingId", t0."Tags"
                FROM "Order" AS t0
                WHERE t0."Total" > (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v)
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingTestOfConditional()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Select(o => (one / zero) > 0 ? o.Total : o.Quantity)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN ((SELECT 1) / 0) > 0 THEN t0."Total" ELSE CAST(t0."Quantity" AS numeric) END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingLeftOperandOfConjunction()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders.Where(o => (one / zero) > 0 && o.IsPaid).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t0."CustomerId", t0."Number", t0."Note", t0."Total", t0."Discount", t0."Quantity", t0."Priority", t0."Points", t0."Weight", t0."IsPaid", t0."IsGift", t0."Status", t0."Options", t0."CreatedAt", t0."PaidAt", t0."ShippedOn", t0."DeliveryTime", t0."TrackingId", t0."Tags"
                FROM "Order" AS t0
                WHERE (((SELECT 1) / 0) > 0) AND t0."IsPaid"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingLeftOperandOfDisjunction()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders.Where(o => (one / zero) > 0 || o.IsPaid).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id", t0."CustomerId", t0."Number", t0."Note", t0."Total", t0."Discount", t0."Quantity", t0."Priority", t0."Points", t0."Weight", t0."IsPaid", t0."IsGift", t0."Status", t0."Options", t0."CreatedAt", t0."PaidAt", t0."ShippedOn", t0."DeliveryTime", t0."TrackingId", t0."Tags"
                FROM "Order" AS t0
                WHERE (((SELECT 1) / 0) > 0) OR t0."IsPaid"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingLeftOperandOfCoalesce()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders
            .Select(o => (decimal?)(one / zero) ?? o.Total)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT COALESCE((SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v), t0."Total")
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandReachedAfterBranch()
    {
        decimal one = 1m;
        decimal zero = 0m;

        Expression query = Orders
            .Select(o => new
            {
                Lazy = o.Id < 0 ? one / zero : o.Total,
                Eager = one / zero,
            })
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN t0."Id" < 0 THEN (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v) ELSE t0."Total" END AS "Lazy", (SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND((SELECT 1.), 30) / 0 AS q OFFSET 0) AS v) AS "Eager"
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    // A filter that holds a failing operation is tested only for the rows the
    // filters before it keep, as AND promises no order and PostgreSQL tests a
    // condition that reads no column before any row.
    [Fact]
    public void DefersFailingOperandOfALaterFilter()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Where(o => o.Id == 99)
            .Where(o => (one / zero) > 0)
            .Select(o => o.Id)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Order" AS t0
                WHERE CASE WHEN t0."Id" = 99 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfALaterFilterOfAGroup()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => g.Where(o => o.Id == 99).Count(o => (one / zero) > 0))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(COUNT(*) FILTER (WHERE CASE WHEN t0."Id" = 99 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END) AS integer)
                FROM "Order" AS t0
                GROUP BY t0."CustomerId"
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfALaterFilterOfAWindowAggregate()
    {
        int one = 1;
        int zero = 0;

        Expression query = Orders
            .Select(o => Orders.Where(x => x.Id == 99).Count(x => (one / zero) > 0))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CAST(COUNT(*) FILTER (WHERE CASE WHEN t0."Id" = 99 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END) OVER () AS integer)
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfALaterFilterOfAJoinedGroup()
    {
        int one = 1;
        int zero = 0;

        Expression query = Customers
            .GroupJoin(
                Orders.Where(x => x.Id == 99),
                c => c.Id,
                o => o.CustomerId,
                (c, os) => new { c, os }
            )
            .SelectMany(
                x => x.os.Where(o => (one / zero) > 0).DefaultIfEmpty(),
                (x, o) => x.c.Id
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT t0."Id"
                FROM "Customer" AS t0
                LEFT JOIN "Order" AS t1 ON CASE WHEN (t0."Id" = t1."CustomerId") AND (t1."Id" = 99) THEN ((SELECT 1) / 0) > 0 ELSE FALSE END
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void DefersFailingOperandOfACorrelationAfterAFilter()
    {
        int one = 1;
        int zero = 0;

        Expression query = Customers
            .Select(c =>
                Orders
                    .Where(x => x.Id == 99)
                    .Where(x => x.CustomerId == c.Id + (one / zero))
                    .Count()
            )
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT (SELECT CAST(COUNT(*) AS integer) FROM "Order" AS t1 WHERE CASE WHEN t1."Id" = 99 THEN t1."CustomerId" = (t0."Id" + ((SELECT 1) / 0)) ELSE FALSE END)
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnFailingOperandOutsideALambda()
    {
        MethodCallExpression take = (MethodCallExpression)Orders.Take(1).Expression;
        Expression query = take.Update(
            null,
            [
                take.Arguments[0],
                Expression.Divide(Expression.Constant(1), Expression.Constant(0)),
            ]
        );

        _ = Assert.Throws<DivideByZeroException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
    }

    // The database has no value of a captured object or sequence to fail on: the
    // exception it throws is the one .NET throws.
    [Fact]
    public void FailsOnFailingMemberOfACapturedObject()
    {
        Order? none = null;

        Expression query = Orders.Where(o => o.Id == none!.Id).Expression;

        _ = Assert.Throws<NullReferenceException>(() =>
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FailsOnFailingElementOfACapturedSequence()
    {
        int[] none = [];
        List<int> few = [1];

        Expression first = Orders.Select(o => none.First() + o.Id).Expression;
        Expression indexed = Orders.Select(o => few[1] + o.Id).Expression;

        _ = Assert.Throws<InvalidOperationException>(() =>
            new PostgreSqlQuery(first).TextValue
        );
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PostgreSqlQuery(indexed).TextValue
        );
    }
}
