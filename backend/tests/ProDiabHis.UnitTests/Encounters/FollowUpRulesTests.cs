using ProDiabHis.Application.Encounters.FollowUps;
using Xunit;

namespace ProDiabHis.UnitTests.Encounters;

public class FollowUpRulesTests
{
    [Theory]
    [InlineData("2026-11-25", 5, "2026-11-30")]  // thu Hai
    [InlineData("2026-11-25", 4, "2026-11-30")]  // 29/11 la Chu nhat -> thu Hai
    [InlineData("2026-11-25", 30, "2026-12-25")]
    public void DateFor_BoQuaChuNhat(string visit, int days, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), FollowUpRules.DateFor(DateOnly.Parse(visit), days));

    [Theory]
    [InlineData(null, 30)]
    [InlineData(0, 30)]
    [InlineData(7, 7)]
    [InlineData(9999, 730)]
    public void AutoDays_TheoToaHoacMacDinh30(int? drugDays, int expected) =>
        Assert.Equal(expected, FollowUpRules.AutoDays(drugDays));

    [Fact]
    public void VnDate_QuaNuaDemVN() =>
        Assert.Equal(new DateOnly(2026, 11, 26), FollowUpRules.VnDate(new DateTime(2026, 11, 25, 17, 30, 0, DateTimeKind.Utc)));

    [Fact]
    public void AppointmentAtUtc_La8GioVN() =>
        Assert.Equal(new DateTime(2026, 11, 30, 1, 0, 0), FollowUpRules.AppointmentAtUtc(new DateOnly(2026, 11, 30)));
}
