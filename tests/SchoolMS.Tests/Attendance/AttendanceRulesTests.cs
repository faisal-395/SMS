using SchoolMS.Application.Attendance;
using SchoolMS.Application.Messaging;
using SchoolMS.Domain.Attendance;
using SchoolMS.Infrastructure.Sms;

namespace SchoolMS.Tests.Attendance;

public class AttendanceRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    [Theory]
    [InlineData(18, 3, false)]
    [InlineData(15, 3, false)]
    [InlineData(14, 3, true)]
    [InlineData(17, 0, true)]
    [InlineData(18, 0, false)]
    public void Dates_lock_after_the_allowed_number_of_days(int day, int daysBack, bool locked) =>
        AttendanceRules.IsLocked(new DateOnly(2026, 12, day), Today, daysBack).Should().Be(locked);

    [Fact]
    public void Holidays_win_over_weekly_off_days()
    {
        var holidays = new Dictionary<DateOnly, string> { [new(2026, 12, 25)] = "Quaid Day" };
        HashSet<DayOfWeek> off = [DayOfWeek.Sunday];
        AttendanceRules.KindOf(new(2026, 12, 25), off, holidays).Should().Be(DayKind.Holiday);
        AttendanceRules.KindOf(new(2026, 12, 20), off, holidays).Should().Be(DayKind.WeeklyOff);
        AttendanceRules.KindOf(new(2026, 12, 21), off, holidays).Should().Be(DayKind.School);
    }

    [Fact]
    public void Percent_counts_late_as_attended_and_leave_as_not()
    {
        new AttendanceCounts(15, 2, 2, 1).Percent.Should().Be(85.0m);
        new AttendanceCounts(2, 1, 0, 0).Percent.Should().Be(66.7m);
        AttendanceCounts.Zero.Percent.Should().BeNull();
        AttendanceCounts.From([AttendanceStatus.Present, AttendanceStatus.Absent, AttendanceStatus.Late, AttendanceStatus.Leave, AttendanceStatus.Present])
            .Should().Be(new AttendanceCounts(2, 1, 1, 1));
    }

    [Fact]
    public void Holiday_ranges_are_clipped_to_the_period()
    {
        var map = AttendanceRules.ExpandHolidays(
            [(new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 2), "Winter break"), (new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25), "Quaid Day")],
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        map.Keys.Should().BeEquivalentTo([new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 25)]);
        map[new DateOnly(2026, 12, 25)].Should().Be("Quaid Day");
    }

    [Fact]
    public void Tapping_cycles_through_the_statuses()
    {
        var s = AttendanceStatus.Present;
        var seen = new List<AttendanceStatus>();
        for (var i = 0; i < 4; i++) { s = AttendanceRules.Next(s); seen.Add(s); }
        seen.Should().Equal(AttendanceStatus.Absent, AttendanceStatus.Late, AttendanceStatus.Leave, AttendanceStatus.Present);
    }

    [Fact]
    public void Weekly_off_days_parse_from_csv()
    {
        new AttendanceSettings { WeeklyOffDays = "0, 6,x,9" }.WeeklyOff.Should().BeEquivalentTo([DayOfWeek.Sunday, DayOfWeek.Saturday]);
    }
}

public class SmsTextTests
{
    [Fact]
    public void Render_replaces_placeholders_case_insensitively_and_keeps_unknown_ones()
    {
        var text = SmsText.Render("Dear Parent, {studentname} of {Class} owes {Amount}. {Unknown}",
            new Dictionary<string, string?> { ["StudentName"] = "Ali Raza", ["Class"] = "Class 5 - A", ["Amount"] = "Rs 3,000" });
        text.Should().Be("Dear Parent, Ali Raza of Class 5 - A owes Rs 3,000. {Unknown}");
        SmsText.UnknownPlaceholders("Hi {StudentName} {Foo} {foo}").Should().Equal("Foo");
    }

    [Fact]
    public void Gsm_text_is_160_per_sms_and_153_per_part()
    {
        SmsText.Measure(new string('a', 160)).Should().Be((160, 1, false));
        SmsText.Measure(new string('a', 161)).Should().Be((161, 2, false));
        SmsText.Measure(new string('a', 306)).Parts.Should().Be(2);
        SmsText.Measure(new string('a', 307)).Parts.Should().Be(3);
        // Extension characters such as € and { take two units.
        SmsText.Measure("€").Units.Should().Be(2);
        SmsText.Measure("").Should().Be((0, 0, false));
    }

    [Fact]
    public void Urdu_text_is_unicode_at_70_per_sms()
    {
        var urdu = new string('ب', 70);
        SmsText.Measure(urdu).Should().Be((70, 1, true));
        SmsText.Measure(urdu + "ب").Should().Be((71, 2, true));
    }

    [Theory]
    [InlineData("0300-1234567", "03001234567")]
    [InlineData("+92 300 1234567", "03001234567")]
    [InlineData("00923001234567", "03001234567")]
    [InlineData("042-35761234", null)]
    [InlineData("0300123", null)]
    [InlineData(null, null)]
    public void Mobiles_are_normalised_and_validated(string? input, string? expected) => SmsText.Mobile(input).Should().Be(expected);

    [Fact]
    public void International_format_replaces_the_leading_zero() => SmsText.International("03001234567").Should().Be("923001234567");

    [Fact]
    public void Http_gateway_fills_and_encodes_the_url()
    {
        var url = HttpSmsGateway.Fill("https://sms.pk/send?to={TO}&text={message}&from={sender}",
            new Dictionary<string, string> { ["to"] = "923001234567", ["message"] = "Fee due: Rs 3,000 & fine", ["sender"] = "SCHOOL" }, Uri.EscapeDataString);
        url.Should().Be("https://sms.pk/send?to=923001234567&text=Fee%20due%3A%20Rs%203%2C000%20%26%20fine&from=SCHOOL");
    }

    [Fact]
    public void Rejected_messages_back_off_exponentially_up_to_two_hours()
    {
        SmsDispatcher.RejectedRetry(1).Should().Be(TimeSpan.FromMinutes(5));
        SmsDispatcher.RejectedRetry(2).Should().Be(TimeSpan.FromMinutes(10));
        SmsDispatcher.RejectedRetry(3).Should().Be(TimeSpan.FromMinutes(20));
        SmsDispatcher.RejectedRetry(10).Should().Be(TimeSpan.FromHours(2));
    }
}
