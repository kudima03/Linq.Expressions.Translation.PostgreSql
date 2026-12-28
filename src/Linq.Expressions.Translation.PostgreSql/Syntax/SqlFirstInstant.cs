namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// The first instant at which the clocks of a zone show a local time or a later one.
// AT TIME ZONE gives the second instant of a time they show twice and, for one they
// skip, an instant as long after the change as the time is after the start of the
// gap. The local time l and the zone z are read many times, so they are named, as
// the columns of a one-row subquery v (OFFSET 0 keeps PostgreSQL from putting their
// expressions back in the place of the names), and with them u, l AT TIME ZONE z,
// and e, l less the offset the zone has 24 hours before u, which is the first
// instant of a time shown twice: the clocks are set back by 24 hours at the most, and
// no zone has changed its offset twice in three days.
//
// The clocks show l at e, unless they were set forward or back within those 24 hours
// past l: then they show it at u. They show it at neither when they skip it, and the
// answer is the change itself: u when they still showed less just before it (l is
// the start of the gap, a midnight that does not exist, say), and otherwise the first
// whole second of the 24 hours up to u at which they show more than l, found among
// every fifth minute and then among the seconds of the five minutes before it. A
// NULL finds no second and is NULL.
//
// The offset is taken as a difference of timestamps and added to a timestamp, as a
// day added to a timestamptz is one of the session's zone.
internal sealed class SqlFirstInstant(SqlExpression local, SqlExpression zone)
    : SqlExpression(typeof(DateTimeOffset))
{
    private const string Before = "(v.u - INTERVAL '24 hours')";

    private const string Changed =
        "(SELECT MIN(s) FROM (SELECT MIN(m) AS m FROM GENERATE_SERIES("
        + "DATE_TRUNC('second', v.u) - INTERVAL '24 hours', "
        + "DATE_TRUNC('second', v.u), INTERVAL '5 minutes') AS m "
        + "WHERE m AT TIME ZONE v.z > v.l) AS c, "
        + "GENERATE_SERIES(c.m - INTERVAL '5 minutes', c.m, INTERVAL '1 second') AS s "
        + "WHERE s AT TIME ZONE v.z > v.l)";

    public override IEnumerable<SqlExpression> Operands => [local, zone];

    public override bool Nullable => local.Nullable || zone.Nullable;

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        _ = writer
            .Append(
                "(SELECT CASE WHEN v.e AT TIME ZONE v.z = v.l THEN v.e "
                    + "WHEN v.u AT TIME ZONE v.z = v.l "
                    + "OR (v.u - INTERVAL '1 microsecond') AT TIME ZONE v.z < v.l "
                    + $"THEN v.u ELSE {Changed} END "
                    + $"FROM (SELECT v.l, v.z, v.u, (v.l - ({Before} AT TIME ZONE v.z "
                    + $"- {Before} AT TIME ZONE 'UTC')) AT TIME ZONE 'UTC' AS e "
                    + "FROM (SELECT v.l, v.z, v.l AT TIME ZONE v.z AS u FROM (SELECT "
            )
            .Render(local, SqlMode.Value)
            .Append(" AS l, ")
            .Render(zone, SqlMode.Value)
            .Append(" AS z OFFSET 0) AS v) AS v) AS v)");
    }
}
