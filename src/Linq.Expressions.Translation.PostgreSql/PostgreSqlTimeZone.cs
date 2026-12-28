namespace Linq.Expressions.Translation.PostgreSql;

// The clocks of a time zone named by a value: timestamp and timestamptz
// AT TIME ZONE zone. A TimeZoneInfo is no counterpart of it: it is found and
// converted with on the client, by the rules of the client's database, in whole
// minutes, and rejects or guesses a local time that a change of the clocks skips or
// repeats. An instant is a DateTimeOffset, a timestamptz: a DateTime of the kind Utc
// converts to one, and its UtcDateTime is one again. A local time is a DateTime of
// the kind Unspecified, a timestamp. The methods exist only in expression trees and
// throw NotSupportedException when called.
//
// The zone is any text: a constant, a captured value or one of the row. It names a
// zone as the IANA time zone database does, an area and a location (Europe/Berlin,
// America/Argentina/Buenos_Aires) or Etc/GMT-3, and UTC or GMT. PostgreSQL would
// also read an abbreviation (MSK, EST, a fixed offset whatever the date), an offset
// and a POSIX rule (UTC+3, and any unknown name that ends in a number, which it puts
// west of UTC); such a text fails the statement, as an unknown name does, when a row
// reaches it. A null zone or time is NULL.
//
// A result outside the years 0001 to 9999, which a DateTime does not hold, fails the
// statement ("timestamp out of range").
public static class PostgreSqlTimeZone
{
    // instant AT TIME ZONE zone: what the clocks of the zone show at the instant.
    public static DateTime LocalTime(DateTimeOffset instant, string zone)
    {
        throw Marker.Called($"{nameof(PostgreSqlTimeZone)}.{nameof(LocalTime)}");
    }

    // local AT TIME ZONE zone: the instant at which the clocks of the zone show the
    // local time. One they show twice, when they are set back, is the second of the
    // two; one they skip, when they are set forward, is read by the offset from before
    // the change, so that 02:30 in a gap from 02:00 to 03:00 is the instant of 03:30.
    public static DateTimeOffset Instant(DateTime local, string zone)
    {
        throw Marker.Called($"{nameof(PostgreSqlTimeZone)}.{nameof(Instant)}");
    }

    // The first instant at which the clocks of the zone show the local time or a later
    // one: the first of the two for a time they show twice, and the instant of the
    // change for one they skip. A later local time never gives an earlier instant, so
    // the instants of the bounds of a local period are the bounds of its instants. It
    // is local AT TIME ZONE zone, corrected near a change of the clocks.
    public static DateTimeOffset FirstInstant(DateTime local, string zone)
    {
        throw Marker.Called($"{nameof(PostgreSqlTimeZone)}.{nameof(FirstInstant)}");
    }
}
