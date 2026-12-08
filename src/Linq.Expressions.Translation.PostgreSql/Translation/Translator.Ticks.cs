using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    private static readonly SqlConstant Origin = new(DateTime.MinValue, typeof(DateTime));

    private static SqlBinary Interval(SqlExpression amount, string unit)
    {
        return new SqlBinary(
            "*",
            SqlBinaryKind.Arithmetic,
            amount,
            new SqlFragment($"INTERVAL '1 {unit}'", typeof(TimeSpan)),
            typeof(TimeSpan),
            amount.Nullable
        );
    }

    // PostgreSQL keeps microseconds, so the ticks below one are truncated. It
    // multiplies an interval by a double precision, which is exact up to 2^53: the
    // ticks of less than an hour.
    private static SqlBinary Microseconds(SqlExpression ticks)
    {
        return Interval(Calculate("/", ticks, Integer(10)), "microsecond");
    }

    // A duration of any count of ticks, 2^53 microseconds of which are 285 years:
    // its whole hours, under 2^28 of them, and the microseconds left over.
    private static SqlBinary Span(SqlExpression ticks)
    {
        SqlConstant hour = new(TimeSpan.TicksPerHour, typeof(long));
        return new SqlBinary(
            "+",
            SqlBinaryKind.Arithmetic,
            Interval(Calculate("/", ticks, hour), "hour"),
            Microseconds(Calculate("%", ticks, hour)),
            typeof(TimeSpan),
            ticks.Nullable
        );
    }

    // Ticks are 100 ns units since 0001-01-01: a duration has them in its seconds.
    private static SqlCast Ticks(SqlExpression duration)
    {
        return new SqlCast(
            Calculate("*", new SqlExtract("EPOCH", duration), Integer(10_000_000)),
            "bigint",
            typeof(long)
        );
    }

    // The ticks of a duration as a double precision number, as .NET converts them
    // to divide them.
    private static SqlCast Inexact(SqlExpression duration)
    {
        return new SqlCast(
            Calculate("*", new SqlExtract("EPOCH", duration), Integer(10_000_000)),
            "double precision",
            typeof(double)
        );
    }

    // A duration divided by another is the quotient of their ticks: PostgreSQL
    // divides no interval by an interval.
    private static SqlBinary Ratio(SqlExpression left, SqlExpression right)
    {
        return new SqlBinary(
            "/",
            SqlBinaryKind.Arithmetic,
            Inexact(left),
            Inexact(right),
            typeof(double),
            left.Nullable || right.Nullable
        );
    }

    // A timestamp is built from whole days and the microseconds left over, as a
    // single interval of microseconds loses precision past 2^53 of them. The days are
    // counted from 0001-01-01, the year of which is 0, which no date has, for ticks
    // before it or past 9999-12-31, where .NET throws.
    private SqlExpression Moment(NewExpression creation)
    {
        SqlExpression ticks = Sql(creation.Arguments[0]);
        SqlConstant day = new(TimeSpan.TicksPerDay, typeof(long));
        SqlFunction origin = new(
            "MAKE_DATE",
            [
                Guarded(Integer(1), [Within(ticks, 0, DateTime.MaxValue.Ticks)], 0),
                Integer(1),
                Integer(1),
            ],
            typeof(DateTime)
        );
        SqlExpression moment = new SqlBinary(
            "+",
            SqlBinaryKind.Arithmetic,
            Shifted(origin, Calculate("/", ticks, day), "day"),
            Microseconds(Calculate("%", ticks, day)),
            typeof(DateTime),
            ticks.Nullable
        );
        return Kind(creation) == DateTimeKind.Utc ? new SqlUtc(moment) : moment;
    }

    private static DateTimeKind Kind(NewExpression creation)
    {
        return creation.Arguments.Count == 1 ? DateTimeKind.Unspecified
            : creation.Arguments[1] is ConstantExpression { Value: DateTimeKind kind }
            && kind != DateTimeKind.Local
                ? kind
            : throw new NotSupportedException(
                "A DateTime is constructed from ticks with a constant kind of Utc or Unspecified; a Local one has no PostgreSQL equivalent."
            );
    }
}
