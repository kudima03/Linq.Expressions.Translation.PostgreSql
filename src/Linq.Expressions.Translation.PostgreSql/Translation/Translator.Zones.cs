using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The markers of PostgreSqlTimeZone: AT TIME ZONE a zone that a value names.
internal sealed partial class Translator
{
    // The names of the IANA database: areas and locations, whose words start with a
    // capital and have no digit, and the zones of a fixed offset. What else PostgreSQL
    // reads as a zone has a digit (an offset, a POSIX rule), no area (an
    // abbreviation) or starts with a small letter (posix/, right/, posixrules).
    private const string ZoneName =
        "UTC|GMT|Etc/GMT([+-]?0|[+]([1-9]|1[0-2])|-([1-9]|1[0-4]))"
        + "|[A-Z][A-Za-z_]+(/[A-Z][A-Za-z_-]*){1,2}";

    [GeneratedRegex($@"\A({ZoneName})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ZoneNames();

    // Put before a text that is no name, it makes one no zone has: a sign starts an
    // offset, which has to go on with a digit.
    private const string Nameless = "-not an IANA time zone: ";

    // timestamp '294277-01-01', where PostgreSQL ends, less timestamp '10000-01-01',
    // and timestamp '0001-01-01' less the first one PostgreSQL has, in hours, which
    // are added to a timestamptz whatever the zone of the session.
    private const long HoursAfter = 2_491_921_032;

    private const long HoursBefore = 41_314_224;

    // An aggregate over all rows that the first instant reads is a subquery, which
    // another subquery can hold, and not a window aggregate.
    private SqlBinary InZone(MethodCallExpression call)
    {
        bool first = call.Method.Name == nameof(PostgreSqlTimeZone.FirstInstant);
        return first ? Plain(() => InZone(call, first)) : InZone(call, first);
    }

    private SqlBinary InZone(MethodCallExpression call, bool first)
    {
        SqlExpression moment = Sql(call.Arguments[0]);
        SqlExpression zone = Zone(Sql(call.Arguments[1]));
        bool instant = call.Arguments[0].Type == typeof(DateTimeOffset);
        return !instant && moment.TimeKind != SqlKind.Unspecified
                ? throw new NotSupportedException(
                    $"'{nameof(PostgreSqlTimeZone)}.{call.Method.Name}' reads a local time, which is no DateTime of the kind Utc: convert an instant to a DateTimeOffset, or give a local time the kind Unspecified with DateTime.SpecifyKind."
                )
            : first
                ? Held(new SqlFirstInstant(Nameable(moment, call), Nameable(zone, call)))
            : Held(
                new SqlBinary(
                    "AT TIME ZONE",
                    SqlBinaryKind.Arithmetic,
                    instant ? Absolute(moment) : moment,
                    zone,
                    call.Type,
                    moment.Nullable || zone.Nullable
                )
            );
    }

    // A DateTime of no kind converted to a DateTimeOffset is left a timestamp, which
    // a comparison converts by itself; AT TIME ZONE would take it for a local time.
    private static SqlExpression Absolute(SqlExpression instant)
    {
        return ScalarTypes.Underlying(instant.Type) == typeof(DateTime)
            ? new SqlCast(instant, "timestamptz", typeof(DateTimeOffset))
            : instant;
    }

    // A constant that is no name is read through a subquery, so that the planner does
    // not fold it and fail the statement before a row reaches it.
    private static SqlExpression Zone(SqlExpression zone)
    {
        return zone is SqlConstant { Value: string name }
            ? ZoneNames().IsMatch(name)
                ? zone
                : new SqlDeferred(Text(Nameless + name))
            : zone is SqlConstant
                ? Declared(zone)
                : new SqlFunction(
                    "REGEXP_REPLACE",
                    [zone, Text($"^(?!({ZoneName})$)"), Text(Nameless)],
                    typeof(string),
                    zone.Nullable
                );
    }

    // A timestamp is moved to where PostgreSQL's range ends as that of a DateTime
    // does, which fails for one past it, and likewise to where it starts, and back:
    // the check reads the value once.
    private static SqlBinary Held(SqlExpression moment)
    {
        return Calculate(
            "+",
            Calculate(
                "-",
                Calculate("+", moment, Hours(HoursAfter)),
                Hours(HoursAfter + HoursBefore)
            ),
            Hours(HoursBefore)
        );
    }

    private static SqlFragment Hours(long hours)
    {
        return new SqlFragment($"INTERVAL '{hours} hours'", typeof(TimeSpan));
    }

    // What a subquery names. It cannot read what its SELECT computes of its rows: a
    // window function or a COUNT(*) written in it is its own, over its one row, while
    // an aggregate of a column is still one of the SELECT, and a computed key of
    // GROUP BY is found there only in such an aggregate, MIN of the one value it has.
    private SqlExpression Nameable(SqlExpression value, MethodCallExpression call)
    {
        bool aggregate = value.Any(part => part.IsAggregate);
        bool key = value.Any(_keys.Contains);
        return value.Any(part =>
                part.IsWindow
                || (part.IsAggregate && !part.Any(column => column is SqlColumn))
            ) || (aggregate && key)
                ? throw new NotSupportedException(
                    $"'{call.Method.Name}' reads a window function, a COUNT(*) or an aggregate beside a computed key of the group, which PostgreSQL does not find in a subquery: read them from a query over the one that computes them."
                )
            : key ? new SqlAggregate("MIN", value, false, null, value.Type)
            : value;
    }

    // The operators that write the marker over windowed rows read them from a derived
    // table, whose columns a subquery names.
    private static Barrier Naming(LambdaExpression selector)
    {
        FirstInstants instants = new();
        _ = instants.Visit(selector.Body);
        return instants.Found ? Barrier.Window : Barrier.None;
    }

    private sealed class FirstInstants : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Found |=
                node.Method.DeclaringType == typeof(PostgreSqlTimeZone)
                && node.Method.Name == nameof(PostgreSqlTimeZone.FirstInstant);
            return base.VisitMethodCall(node);
        }
    }
}
