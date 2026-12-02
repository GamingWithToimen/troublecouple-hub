using Shouldly;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Domain.Tests.Users;

public sealed class QuietHoursTests
{
    [Theory]
    [InlineData("01:00", "01:00", "09:00", true)]
    [InlineData("08:59", "01:00", "09:00", true)]
    [InlineData("09:00", "01:00", "09:00", false)]
    [InlineData("00:59", "01:00", "09:00", false)]
    [InlineData("02:00", "23:00", "07:00", true)]
    [InlineData("23:00", "23:00", "07:00", true)]
    [InlineData("12:00", "23:00", "07:00", false)]
    public void Start_is_inside_and_end_is_outside_also_across_midnight(string now, string start, string end, bool quiet) =>
        QuietHours.Contains(TimeOnly.Parse(now), TimeOnly.Parse(start), TimeOnly.Parse(end)).ShouldBe(quiet);
}
