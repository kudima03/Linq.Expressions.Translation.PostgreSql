namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests.Infrastructure;

// The markers of PostgreSqlTimeZone in memory, from the offsets TimeZoneInfo has,
// which are whole minutes: for zones and times without an offset of seconds. Each is
// computed from its definition, not as the statement computes it.
public static class MemoryTimeZone
{
    public static DateTime LocalTime(DateTimeOffset instant, string zone)
    {
        return Clock(instant.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(zone));
    }

    // The offset after a change of the clocks is taken where they show the local time
    // by it, and otherwise the one before.
    public static DateTimeOffset Instant(DateTime local, string zone)
    {
        TimeZoneInfo clocks = TimeZoneInfo.FindSystemTimeZoneById(zone);
        DateTime utc = DateTime.SpecifyKind(local, DateTimeKind.Utc);
        DateTime after = utc - clocks.GetUtcOffset(utc.AddDays(1));
        return Clock(after, clocks) == local
            ? after
            : utc - clocks.GetUtcOffset(utc.AddDays(-1));
    }

    // The minutes from before the local time on, up to the first one at which the
    // clocks show it or a later time: when the clocks run on into that minute, the
    // instant is within the one before it, and otherwise they changed at the minute.
    public static DateTimeOffset FirstInstant(DateTime local, string zone)
    {
        TimeZoneInfo clocks = TimeZoneInfo.FindSystemTimeZoneById(zone);
        DateTime minute = new DateTime(
            local.Ticks - (local.Ticks % TimeSpan.TicksPerMinute),
            DateTimeKind.Utc
        ).AddDays(-1);
        while (Clock(minute, clocks) < local)
        {
            minute = minute.AddMinutes(1);
        }
        DateTime within = minute - (Clock(minute, clocks) - local);
        return Clock(within, clocks) == local ? within : minute;
    }

    private static DateTime Clock(DateTime instant, TimeZoneInfo clocks)
    {
        return DateTime.SpecifyKind(
            instant + clocks.GetUtcOffset(instant),
            DateTimeKind.Unspecified
        );
    }
}
