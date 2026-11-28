namespace TroubleCouple.Domain.Streams;

/// <summary>The form works in workspace time (Europe/Amsterdam); the database stores UTC.</summary>
public static class WorkspaceTime
{
    public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time, string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        // A time skipped by the spring clock change (02:30) does not exist: use the same wall time an hour later.
        while (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        // An autumn time that happens twice resolves to its first occurrence (daylight time).
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static (DateOnly Date, TimeOnly Time) ToLocal(DateTimeOffset utc, string timeZoneId)
    {
        var local = TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
        return (DateOnly.FromDateTime(local.DateTime), TimeOnly.FromDateTime(local.DateTime));
    }
}
