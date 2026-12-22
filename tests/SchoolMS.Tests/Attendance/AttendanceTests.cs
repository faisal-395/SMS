using SchoolMS.Licensing;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Messaging;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Messaging;
using SchoolMS.Domain.Staffing;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Sms;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Attendance;

public class AttendanceTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>Today is Friday 18 Dec 2026 (Pakistan time).</summary>
    private static readonly DateOnly Today = new(2026, 12, 18);

    private sealed record World(TestFactory F, FixedClock Clock, Guid Session, Guid C1A, Guid C2A)
    {
        public async Task<Guid> AdmitAsync(string name, string mobile, Guid section, Guid? family = null, DateOnly? dob = null) =>
            await Services.Students(F).AdmitAsync(new AdmissionModel
            {
                SessionId = Session, SectionId = section, ExistingFamilyId = family,
                Student = new StudentEditModel { FullName = name, FatherName = "Tariq Mehmood", Gender = Gender.Male, DateOfBirth = dob, AdmissionDate = new(2026, 4, 1) },
                Guardian = new GuardianModel { Name = "Tariq Mehmood", Relation = "Father", Mobile = mobile },
            });

        public Task<AttendanceSaveResult> MarkAsync(Guid section, DateOnly date, params (Guid Student, AttendanceStatus Status)[] entries) =>
            Services.Attendance(F).SaveAsync(new SaveAttendanceRequest(section, date, entries.Select(e => new AttendanceEntry(e.Student, e.Status)).ToList()));

        public async Task<List<SmsOutbox>> OutboxAsync()
        {
            await using var db = F.CreateDb();
            return await db.SmsOutbox.AsNoTracking().OrderBy(m => m.CreatedAt).ToListAsync();
        }
    }

    private async Task<World> NewWorldAsync()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 18, 5, 0, 0, DateTimeKind.Utc));
        var f = database.CreateFactory(await database.CreateSchoolAsync(), clock: clock);
        await using var db = f.CreateDb();
        var session = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        var c1 = new SchoolClass { Name = "Class 1", DisplayOrder = 1 };
        var c2 = new SchoolClass { Name = "Class 2", DisplayOrder = 2 };
        Section a1 = new() { Name = "A" }, a2 = new() { Name = "A" };
        c1.Sections.Add(a1); c2.Sections.Add(a2);
        db.AcademicSessions.Add(session);
        db.Classes.AddRange(c1, c2);
        await db.SaveChangesAsync();
        return new World(f, clock, session.Id, a1.Id, a2.Id);
    }

    [Fact]
    public async Task Sheet_defaults_to_present_and_saving_twice_updates_in_place()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        await w.AdmitAsync("Hamza", "0300-1000003", w.C2A);

        var sheet = await Services.Attendance(w.F).GetSheetAsync(w.C1A, Today);
        sheet.Rows.Should().HaveCount(2).And.OnlyContain(r => r.Status == AttendanceStatus.Present && !r.IsSaved);
        sheet.AlreadyMarked.Should().BeFalse();
        sheet.CanSave.Should().BeTrue();

        (await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Present), (bilal, AttendanceStatus.Late))).Counts
            .Should().Be(new AttendanceCounts(1, 0, 1, 0));
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Leave), (bilal, AttendanceStatus.Present));

        await using var db = w.F.CreateDb();
        var rows = await db.StudentAttendance.Where(a => a.Date == Today).ToListAsync();
        rows.Should().HaveCount(2);
        rows.Single(r => r.StudentId == ali).Status.Should().Be(AttendanceStatus.Leave);
        (await Services.Attendance(w.F).GetSheetAsync(w.C1A, Today)).AlreadyMarked.Should().BeTrue();
    }

    [Fact]
    public async Task Absent_alerts_are_queued_once_and_withdrawn_when_corrected()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali Raza", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);

        (await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent), (bilal, AttendanceStatus.Present))).SmsQueued.Should().Be(1);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent), (bilal, AttendanceStatus.Present));
        var outbox = await w.OutboxAsync();
        outbox.Should().ContainSingle();
        outbox[0].To.Should().Be("03001000001");
        outbox[0].Purpose.Should().Be(SmsPurpose.AbsentAlert);
        outbox[0].Body.Should().Contain("Ali Raza (Class 1 - A) is absent").And.Contain("18-Dec-2026").And.Contain("Test School");

        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Present), (bilal, AttendanceStatus.Present));
        (await w.OutboxAsync()).Single().Status.Should().Be(SmsStatus.Cancelled);

        (await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent), (bilal, AttendanceStatus.Present))).SmsQueued.Should().Be(1);
        (await w.OutboxAsync()).Single().Status.Should().Be(SmsStatus.Pending);
    }

    [Fact]
    public async Task No_alerts_for_back_dated_attendance_or_when_switched_off()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        (await w.MarkAsync(w.C1A, Today.AddDays(-1), (ali, AttendanceStatus.Absent))).SmsQueued.Should().Be(0);

        await Services.AttendanceSetup(w.F).SaveSettingsAsync(new AttendanceSettingsModel { EditDaysBack = 3, AbsentSms = false });
        (await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent))).SmsQueued.Should().Be(0);
        (await w.OutboxAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Old_attendance_is_locked_except_for_admins()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        w.F.User.AllPermissions = false;
        w.F.User.Permissions.Add(Permissions.Attendance.Mark);

        await w.MarkAsync(w.C1A, Today.AddDays(-3), (ali, AttendanceStatus.Present));
        (await Services.Attendance(w.F).GetSheetAsync(w.C1A, Today.AddDays(-4))).IsLocked.Should().BeTrue();
        await FluentActions.Awaiting(() => w.MarkAsync(w.C1A, Today.AddDays(-4), (ali, AttendanceStatus.Present)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*older than 3 day(s)*");

        w.F.User.Permissions.Add(Permissions.Attendance.EditLocked);
        await w.MarkAsync(w.C1A, Today.AddDays(-4), (ali, AttendanceStatus.Present));
    }

    [Fact]
    public async Task Holidays_and_future_dates_cannot_be_marked()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await Services.AttendanceSetup(w.F).SaveHolidayAsync(new HolidayModel { Title = "Winter break", FromDate = Today.AddDays(-2), ToDate = Today.AddDays(-1) });

        var sheet = await Services.Attendance(w.F).GetSheetAsync(w.C1A, Today.AddDays(-1));
        sheet.DayKind.Should().Be(DayKind.Holiday);
        sheet.HolidayTitle.Should().Be("Winter break");
        await FluentActions.Awaiting(() => w.MarkAsync(w.C1A, Today.AddDays(-1), (ali, AttendanceStatus.Present)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*holiday (Winter break)*");
        await FluentActions.Awaiting(() => w.MarkAsync(w.C1A, Today.AddDays(1), (ali, AttendanceStatus.Present)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*future*");
        await FluentActions.Awaiting(() => Services.AttendanceSetup(w.F).SaveHolidayAsync(new HolidayModel { Title = "Overlap", FromDate = Today.AddDays(-1), ToDate = Today }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*overlap*");
    }

    [Fact]
    public async Task Teachers_can_only_mark_their_own_sections()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var hamza = await w.AdmitAsync("Hamza", "0300-1000003", w.C2A);
        await using (var db = w.F.CreateDb())
        {
            var t = new Staff { EmployeeNo = "EMP-001", FullName = "Ayesha", IsTeacher = true, JoinDate = new(2020, 1, 1) };
            db.Staff.Add(t);
            (await db.Sections.FirstAsync(s => s.Id == w.C1A)).ClassTeacherId = t.Id;
            await db.SaveChangesAsync();
            w.F.User.StaffId = t.Id;
        }
        w.F.User.AllPermissions = false;
        w.F.User.Roles.Add(Roles.Teacher);
        w.F.User.Permissions.UnionWith([Permissions.Attendance.Mark, Permissions.Attendance.Reports]);

        (await Services.Attendance(w.F).AllowedSectionsAsync(Today)).Should().BeEquivalentTo([w.C1A]);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Present));
        await FluentActions.Awaiting(() => w.MarkAsync(w.C2A, Today, (hamza, AttendanceStatus.Present))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => w.MarkAsync(w.C1A, Today, (hamza, AttendanceStatus.Present)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*not in this section*");
        (await Services.AttendanceReports(w.F).DailyAsync(Today)).Unmarked.Should().BeEmpty("teachers only see their own sections");
    }

    [Fact]
    public async Task Register_and_percentages_leave_out_holidays()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        // 1–4 Dec: Ali P, A, L, P; Bilal P, P, P, Lv.
        AttendanceStatus[] aliDays = [AttendanceStatus.Present, AttendanceStatus.Absent, AttendanceStatus.Late, AttendanceStatus.Present];
        AttendanceStatus[] bilalDays = [AttendanceStatus.Present, AttendanceStatus.Present, AttendanceStatus.Present, AttendanceStatus.Leave];
        w.F.User.Permissions.Add(Permissions.Attendance.EditLocked);
        for (var i = 0; i < 4; i++) await w.MarkAsync(w.C1A, new DateOnly(2026, 12, 1 + i), (ali, aliDays[i]), (bilal, bilalDays[i]));
        // The 4th later becomes a holiday: it no longer counts.
        await Services.AttendanceSetup(w.F).SaveHolidayAsync(new HolidayModel { Title = "Rain", FromDate = new(2026, 12, 4), ToDate = new(2026, 12, 4) });

        var register = await Services.AttendanceReports(w.F).RegisterAsync(w.C1A, new DateOnly(2026, 12, 1));
        register.Days.Should().HaveCount(31);
        register.Days[5].Kind.Should().Be(DayKind.WeeklyOff, "6 Dec 2026 is a Sunday");
        register.Days[3].Kind.Should().Be(DayKind.Holiday);
        register.SchoolDays.Should().Be(3);
        var aliRow = register.Rows.Single(r => r.StudentId == ali);
        aliRow.Cells[1].Should().Be(AttendanceStatus.Absent);
        aliRow.Counts.Should().Be(new AttendanceCounts(1, 1, 1, 0));
        aliRow.Counts.Percent.Should().Be(66.7m);
        register.Rows.Single(r => r.StudentId == bilal).Counts.Percent.Should().Be(100m);

        var pct = await Services.AttendanceReports(w.F).PercentagesAsync(new PercentFilter(new(2026, 12, 1), new(2026, 12, 31), SectionId: w.C1A, Below: 75));
        pct.Should().ContainSingle().Which.StudentId.Should().Be(ali);

        (await Services.AttendanceReports(w.F).StudentSummaryAsync(ali)).Counts.Should().Be(new AttendanceCounts(1, 1, 1, 0));
        var month = await Services.AttendanceReports(w.F).StudentMonthAsync(ali, new DateOnly(2026, 12, 1));
        month[1].Status.Should().Be(AttendanceStatus.Absent);
        month[3].Kind.Should().Be(DayKind.Holiday);

        (await Services.AttendanceReports(w.F).RegisterPdfAsync(w.C1A, new DateOnly(2026, 12, 1))).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Daily_report_lists_absentees_and_unmarked_sections()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        await w.AdmitAsync("Hamza", "0300-1000003", w.C2A);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent), (bilal, AttendanceStatus.Late));

        var daily = await Services.AttendanceReports(w.F).DailyAsync(Today);
        daily.Counts.Should().Be(new AttendanceCounts(0, 1, 1, 0));
        daily.Absentees.Select(a => (a.Name, a.Status)).Should().Equal(("Ali", AttendanceStatus.Absent), ("Bilal", AttendanceStatus.Late));
        daily.Absentees[0].SmsStatus.Should().Be("Pending");
        daily.Unmarked.Should().ContainSingle().Which.Label.Should().Be("Class 2 - A");
    }

    // ---- SMS ----

    private sealed class FakeGateway(params SmsSendOutcome[] outcomes) : ISmsGateway
    {
        private readonly Queue<SmsSendOutcome> _outcomes = new(outcomes);
        public List<(string To, string Text)> Sent { get; } = [];
        public SmsProvider Provider => SmsProvider.Http;

        public Task<SmsSendResult> SendAsync(string mobile, string text, SmsSettings settings, CancellationToken ct = default)
        {
            var outcome = _outcomes.Count > 0 ? _outcomes.Dequeue() : SmsSendOutcome.Sent;
            if (outcome == SmsSendOutcome.Sent) Sent.Add((mobile, text));
            return Task.FromResult(new SmsSendResult(outcome, outcome == SmsSendOutcome.Sent ? null : outcome.ToString(), "ref-1"));
        }
    }

    private static Task UseHttpAsync(World w) => Services.Sms(w.F).SaveSettingsAsync(new SmsSettingsModel
    {
        Provider = SmsProvider.Http, UrlTemplate = "https://sms.example.pk/send?to={to}&text={message}", MaxAttempts = 2,
    });

    [Fact]
    public async Task Without_the_sms_module_no_absent_alerts_are_queued_or_sent()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent));
        (await w.OutboxAsync()).Should().ContainSingle("queued while SMS was licensed");

        w.F.License.Modules = new HashSet<string> { LicenseModules.Attendance };
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        (await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent), (bilal, AttendanceStatus.Absent))).SmsQueued.Should().Be(0);

        await UseHttpAsync(w);
        var gateway = new FakeGateway();
        (await Services.Dispatcher(w.F, gateway).ProcessAsync()).Sent.Should().Be(0);
        gateway.Sent.Should().BeEmpty();
        (await w.OutboxAsync()).Single().Status.Should().Be(SmsStatus.Pending, "it goes out once SMS is added to the licence");
    }

    [Fact]
    public async Task Messages_wait_in_the_outbox_until_a_gateway_is_configured()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent));
        var gateway = new FakeGateway();
        var none = new NullSmsGateway(Microsoft.Extensions.Logging.Abstractions.NullLogger<NullSmsGateway>.Instance);

        (await Services.Dispatcher(w.F, none, gateway).ProcessAsync()).NotConfigured.Should().BeTrue();
        var waiting = (await w.OutboxAsync()).Single();
        waiting.Status.Should().Be(SmsStatus.Pending);
        waiting.Attempts.Should().Be(0);
        waiting.NextAttemptAt.Should().BeAfter(w.Clock.UtcNow, "the queue is not hammered while nothing can send");

        // Saving a provider makes waiting messages due straight away.
        await UseHttpAsync(w);
        var result = await Services.Dispatcher(w.F, none, gateway).ProcessAsync();
        result.Sent.Should().Be(1);
        gateway.Sent.Should().ContainSingle().Which.To.Should().Be("03001000001");
        var sent = (await w.OutboxAsync()).Single();
        sent.Status.Should().Be(SmsStatus.Sent);
        sent.SentAt.Should().NotBeNull();
        (await Services.Sms(w.F).StatsAsync()).SentToday.Should().Be(1);
    }

    [Fact]
    public async Task Offline_failures_are_retried_without_counting_and_rejections_fail_after_max_attempts()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await UseHttpAsync(w);
        await Services.Sms(w.F).QueueBulkAsync(new BulkSmsRequest { Audience = SmsAudience.Students, StudentIds = [ali], Body = "Hello {StudentName}" });

        var gateway = new FakeGateway(SmsSendOutcome.Transient, SmsSendOutcome.Rejected, SmsSendOutcome.Rejected);
        (await Services.Dispatcher(w.F, gateway).ProcessAsync()).Deferred.Should().Be(1);
        var m = (await w.OutboxAsync()).Single();
        m.Status.Should().Be(SmsStatus.Pending);
        m.Attempts.Should().Be(0);

        // Not due yet: nothing happens.
        (await Services.Dispatcher(w.F, gateway).ProcessAsync()).DidWork.Should().BeFalse();

        w.Clock.UtcNow = w.Clock.UtcNow.AddMinutes(3);
        (await Services.Dispatcher(w.F, gateway).ProcessAsync()).Rejected.Should().Be(1);
        (await w.OutboxAsync()).Single().Attempts.Should().Be(1);

        w.Clock.UtcNow = w.Clock.UtcNow.AddMinutes(6);
        await Services.Dispatcher(w.F, gateway).ProcessAsync();
        m = (await w.OutboxAsync()).Single();
        m.Status.Should().Be(SmsStatus.Failed);
        m.LastError.Should().Be("Rejected");

        (await Services.Sms(w.F).RetryAsync([m.Id])).Should().Be(1);
        await Services.Dispatcher(w.F, gateway).ProcessAsync();
        (await w.OutboxAsync()).Single().Status.Should().Be(SmsStatus.Sent);
    }

    [Fact]
    public async Task Unsent_absent_alerts_expire_the_next_day()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.MarkAsync(w.C1A, Today, (ali, AttendanceStatus.Absent));
        await UseHttpAsync(w);
        w.Clock.UtcNow = w.Clock.UtcNow.AddDays(1);

        (await Services.Dispatcher(w.F, new FakeGateway()).ProcessAsync()).Expired.Should().Be(1);
        (await w.OutboxAsync()).Single().Status.Should().Be(SmsStatus.Cancelled);
    }

    [Fact]
    public async Task Bulk_messages_go_once_per_family_and_skip_missing_mobiles()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C2A, dob: new(2016, 1, 1));
        var family = (await Services.Students(w.F).GetProfileAsync(ali)).FamilyId;
        await w.AdmitAsync("Sara", "0300-1000001", w.C1A, family: family, dob: new(2018, 1, 1));
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        await using (var db = w.F.CreateDb())
        {
            var guardianId = await db.Students.Where(s => s.Id == bilal).Select(s => s.GuardianId).SingleAsync();
            (await db.Guardians.SingleAsync(g => g.Id == guardianId)).Mobile = null;
            await db.SaveChangesAsync();
        }

        var request = new BulkSmsRequest { Body = "Dear Parent of {StudentName}, school is closed on {Date}.", Date = new(2026, 12, 25) };
        var preview = await Services.Sms(w.F).PreviewBulkAsync(request);
        preview.Recipients.Should().ContainSingle().Which.Text.Should().Be("Dear Parent of Ali, school is closed on 25-Dec-2026.");
        preview.SkippedNoMobile.Should().Be(1);

        request.OnePerFamily = false;
        request.Audience = SmsAudience.Section;
        request.SectionId = w.C1A;
        (await Services.Sms(w.F).QueueBulkAsync(request)).Should().Be(new QueueResult(1, 1));
        (await w.OutboxAsync()).Single().Body.Should().Contain("Sara");

        await FluentActions.Awaiting(() => Services.Sms(w.F).PreviewBulkAsync(new BulkSmsRequest { Body = "Hi {Nmae}" }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*{Nmae}*");
    }

    [Fact]
    public async Task Fee_reminders_include_the_outstanding_amount()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await using (var db = w.F.CreateDb())
        {
            var tuition = new FeeHead { Name = "Tuition Fee", Frequency = FeeFrequency.Monthly, DisplayOrder = 1 };
            db.FeeHeads.Add(tuition);
            var classId = await db.Sections.Where(s => s.Id == w.C1A).Select(s => s.ClassId).SingleAsync();
            db.FeeStructures.Add(new FeeStructure { SessionId = w.Session, ClassId = classId, FeeHead = tuition, Amount = 3000 });
            db.FeeSettings.Add(new FeeSettings { DueDay = 10 });
            await db.SaveChangesAsync();
        }
        await Services.Vouchers(w.F).GenerateAsync(new GenerateRequest(w.Session, new DateOnly(2026, 11, 1)));

        var template = (await Services.Sms(w.F).TemplatesAsync(SmsPurpose.FeeReminder)).Single();
        var result = await Services.Sms(w.F).QueueFeeRemindersAsync(new FeeReminderRequest([ali], template.Body, Today.AddDays(5)));
        result.Queued.Should().Be(1);
        var m = (await w.OutboxAsync()).Single();
        m.Purpose.Should().Be(SmsPurpose.FeeReminder);
        m.Body.Should().Contain("fee of Rs 3,000 for Ali (Class 1 - A)").And.Contain("by 23-Dec-2026");
    }

    [Fact]
    public async Task Templates_reject_unknown_placeholders()
    {
        var w = await NewWorldAsync();
        await FluentActions.Awaiting(() => Services.Sms(w.F).SaveTemplateAsync(new SmsTemplateModel { Name = "Bad", Body = "Hi {Student}" }))
            .Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Services.Sms(w.F).TemplatesAsync()).Should().HaveCount(4, "the standard templates are added on first use");
    }
}
