using System.Reflection;
using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    private static readonly HashSet<Type> Temporal =
    [
        typeof(DateTime),
        typeof(DateTimeOffset),
        typeof(DateOnly),
        typeof(TimeOnly),
    ];

    private static readonly Dictionary<string, string> DateParts = new()
    {
        [nameof(DateTime.Year)] = "YEAR",
        [nameof(DateTime.Month)] = "MONTH",
        [nameof(DateTime.Day)] = "DAY",
        [nameof(DateTime.Hour)] = "HOUR",
        [nameof(DateTime.Minute)] = "MINUTE",
        [nameof(DateTime.Second)] = "SECOND",
        [nameof(DateTime.DayOfYear)] = "DOY",
        [nameof(DateTime.DayOfWeek)] = "DOW",
    };

    // The ticks of the units a duration is totalled in.
    private static readonly Dictionary<string, long> Totals = new()
    {
        [nameof(TimeSpan.TotalDays)] = TimeSpan.TicksPerDay,
        [nameof(TimeSpan.TotalHours)] = TimeSpan.TicksPerHour,
        [nameof(TimeSpan.TotalMinutes)] = TimeSpan.TicksPerMinute,
        [nameof(TimeSpan.TotalSeconds)] = TimeSpan.TicksPerSecond,
        [nameof(TimeSpan.TotalMilliseconds)] = TimeSpan.TicksPerMillisecond,
    };

    private static readonly Dictionary<string, string> Durations = new()
    {
        [nameof(TimeSpan.Days)] = "DAY",
        [nameof(TimeSpan.Hours)] = "HOUR",
        [nameof(TimeSpan.Minutes)] = "MINUTE",
        [nameof(TimeSpan.Seconds)] = "SECOND",
    };

    private static readonly Dictionary<string, string> Fractions = new()
    {
        [nameof(DateTime.Millisecond)] = "MILLISECONDS",
        [nameof(DateTime.Microsecond)] = "MICROSECONDS",
    };

    private SqlExpression ScalarMember(SqlExpression owner, MemberInfo member)
    {
        Type type = ((PropertyInfo)member).PropertyType;
        SqlExpression local = Local(owner);
        return member switch
        {
            { Name: nameof(Nullable<>.Value) } when IsNullable(member) => Required(
                owner,
                type
            ),
            { Name: nameof(Nullable<>.HasValue) } when IsNullable(member) =>
                new SqlIsNull(owner, true),
            { Name: nameof(string.Length) } when member.DeclaringType == typeof(string) =>
                new SqlFunction("LENGTH", [owner], type),
            { Name: nameof(DateTime.Date) } => new SqlFunction(
                "DATE_TRUNC",
                [Text("day"), Clock(local)],
                type
            ),
            { Name: nameof(DateTime.TimeOfDay) } => new SqlBinary(
                "-",
                SqlBinaryKind.Arithmetic,
                Clock(local),
                new SqlFunction("DATE_TRUNC", [Text("day"), Clock(local)], local.Type),
                type,
                owner.Nullable
            ),
            { Name: nameof(DateTimeOffset.UtcDateTime) } => new SqlUtc(
                Zoned(owner, type)
            ),
            { Name: nameof(DateOnly.DayNumber) } => Calculate(
                "-",
                owner,
                new SqlConstant(DateOnly.MinValue, typeof(DateOnly))
            ),
            { Name: nameof(DateTime.Ticks) }
                when member.DeclaringType == typeof(DateTime) => Ticks(
                Calculate("-", owner, Origin)
            ),
            { Name: nameof(TimeOnly.Ticks) }
                when member.DeclaringType == typeof(TimeOnly) => Ticks(owner),
            _ when member.DeclaringType == typeof(TimeSpan) => Duration(
                owner,
                member,
                type
            ),
            _ when Temporal.Contains(member.DeclaringType!)
                    && DateParts.TryGetValue(member.Name, out string? part) =>
                new SqlCast(Extracted(part, local), "integer", type),
            _ when Temporal.Contains(member.DeclaringType!)
                    && Fractions.TryGetValue(member.Name, out string? fraction) =>
                Calculate(
                    "%",
                    new SqlCast(Extracted(fraction, local), "integer", type),
                    Integer(1000)
                ),
            _ => throw Unsupported.Member(member),
        };
    }

    // The parts of a DateTimeOffset are those of the time at its offset. A
    // timestamptz keeps none and is read in the time zone of the session: an instant
    // whose offset is known, a constant or one computed from it, is read as the
    // timestamp at that offset. One a local time was converted to is read as that time.
    private SqlExpression Local(SqlExpression moment)
    {
        return LocalTime(moment) is SqlExpression local ? local
            : moment.Offset is TimeSpan offset
                ? new SqlBinary(
                    "AT TIME ZONE",
                    SqlBinaryKind.Arithmetic,
                    moment,
                    new SqlFragment(
                        $"INTERVAL '{(offset < TimeSpan.Zero ? "-" : "+")}{offset:hh\\:mm}'",
                        typeof(TimeSpan)
                    ),
                    typeof(DateTime),
                    moment.Nullable
                )
            : moment;
    }

    // The date of an instant is a midnight of no zone, and its time of day what the
    // clocks show, not the time elapsed since a midnight before they change: both are
    // those of the timestamp the session time zone shows it as.
    private static SqlExpression Clock(SqlExpression moment)
    {
        return ScalarTypes.Underlying(moment.Type) == typeof(DateTimeOffset)
            ? new SqlCast(moment, "timestamp", typeof(DateTime))
            : moment;
    }

    // The whole fields of an interval come out once its hours are carried into
    // days, as .NET always keeps them. A total is the ticks divided by those of its
    // unit as double precision numbers, the division .NET makes: divided as a
    // numeric and converted once, the seconds may differ in the last digit.
    private static SqlExpression Duration(
        SqlExpression owner,
        MemberInfo member,
        Type type
    )
    {
        SqlExpression justified = new SqlFunction("JUSTIFY_HOURS", [owner], owner.Type);
        return member.Name switch
        {
            _ when Totals.TryGetValue(member.Name, out long unit) => Calculate(
                "/",
                Inexact(owner),
                new SqlConstant(unit, typeof(long))
            ),
            nameof(TimeSpan.Ticks) => Ticks(owner),
            _ when Durations.TryGetValue(member.Name, out string? field) => new SqlCast(
                Extracted(field, justified),
                "integer",
                type
            ),
            nameof(TimeSpan.Milliseconds) => Calculate(
                "%",
                new SqlCast(Extracted("MILLISECONDS", justified), "integer", type),
                Integer(1000)
            ),
            _ => throw Unsupported.Member(member),
        };
    }

    private static SqlExpression Extracted(string field, SqlExpression owner)
    {
        SqlExtract extract = new(field, owner);
        // The fraction below a second or millisecond is truncated away in C#.
        return field is "SECOND" or "MILLISECONDS"
            ? new SqlFunction("TRUNC", [extract], typeof(decimal))
            : extract;
    }

    // Only the clocks reach here; everything else static is evaluated.
    private static SqlExpression StaticMember(MemberInfo member)
    {
        SqlFragment local = new("LOCALTIMESTAMP", typeof(DateTime));
        return member.DeclaringType != typeof(DateTime)
            ? member.Name == nameof(DateTimeOffset.UtcNow)
                ? new SqlOffset(Now(member), TimeSpan.Zero)
                : Now(member)
            : member.Name switch
            {
                nameof(DateTime.Now) => local,
                nameof(DateTime.Today) => new SqlFunction(
                    "DATE_TRUNC",
                    [Text("day"), local],
                    typeof(DateTime)
                ),
                _ => new SqlUtc(Zoned(Now(member), typeof(DateTime))),
            };
    }

    private static SqlFunction Now(MemberInfo member)
    {
        return new SqlFunction("NOW", [], ((PropertyInfo)member).PropertyType);
    }

    private static SqlConstant Text(string text)
    {
        return new SqlConstant(text, typeof(string));
    }

    private static SqlConstant Integer(int value)
    {
        return new SqlConstant(value, typeof(int));
    }

    private static bool IsNullable(MemberInfo member)
    {
        return Nullable.GetUnderlyingType(member.DeclaringType!) is not null;
    }
}
