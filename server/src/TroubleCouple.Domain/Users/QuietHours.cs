namespace TroubleCouple.Domain.Users;

public static class QuietHours
{
    /// <summary>Start is inside, end is outside; a period such as 23:00–07:00 crosses midnight.</summary>
    public static bool Contains(TimeOnly now, TimeOnly start, TimeOnly end) =>
        start <= end ? now >= start && now < end : now >= start || now < end;
}
