namespace Users.Application;

internal static class Clock
{
    /// <summary>
    /// The current time in UTC, cut to the microsecond. PostgreSQL keeps microseconds and .NET's
    /// clock counts in tenths of one: without the cut, the time of a block in the UserBlocked event
    /// would differ from the one stored, and 01 §5 answers a second BlockUser "with the stored
    /// reason and time", which must be the same event again.
    /// </summary>
    public static DateTime UtcNowAsStored(this TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }

    /// <summary>A stored UTC time as the moment a message carries.</summary>
    public static DateTimeOffset AsMoment(this DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
}
