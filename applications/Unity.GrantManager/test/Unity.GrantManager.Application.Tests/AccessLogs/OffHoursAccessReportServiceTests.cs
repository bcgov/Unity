using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Unity.GrantManager.Settings;
using Unity.Notifications.EmailNotifications;
using Volo.Abp.Data;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Xunit;

namespace Unity.GrantManager.AccessLogs;

public class OffHoursAccessReportServiceTests : GrantManagerApplicationTestBase
{
    // Mondays at 8:00am Pacific
    private static readonly DateTime FirstMonday = new(2026, 7, 6, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SecondMonday = FirstMonday.AddDays(7);

    private readonly IEmailNotificationService _emails = Substitute.For<IEmailNotificationService>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly List<EmailMessageParams> _sent = [];
    private readonly OffHoursAccessSettingsManager _settings;
    private HttpStatusCode _status = HttpStatusCode.Created;

    public OffHoursAccessReportServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
    {
        _settings = GetRequiredService<OffHoursAccessSettingsManager>();
        _emails.SendEmailNotification(Arg.Do<EmailMessageParams>(_sent.Add), Arg.Any<string?>())
            .Returns(_ => new HttpResponseMessage(_status));
    }

    [Fact]
    public async Task Should_Send_Once_Per_Week_Starting_At_The_Next_Scheduled_Time()
    {
        await ConfigureAsync(enabled: true);

        await RunAtAsync(FirstMonday.AddHours(1));
        await RunAtAsync(SecondMonday.AddMinutes(-1));
        _sent.ShouldBeEmpty();

        await RunAtAsync(SecondMonday.AddMinutes(2));
        await RunAtAsync(SecondMonday.AddMinutes(7));
        _sent.Count.ShouldBe(1);
        _sent[0].EmailTo.ShouldBe("a@example.com,b@example.com");
        _sent[0].Subject.ShouldContain("Jul 6 - Jul 13");
        _sent[0].Subject.ShouldEndWith("(uat-unity.example.com)");
    }

    [Fact]
    public async Task Should_Wait_For_The_Next_Scheduled_Time_After_A_Schedule_Change()
    {
        await ConfigureAsync(enabled: true);
        await RunAtAsync(FirstMonday);

        // Moved on Friday from Monday to Wednesday, which makes last Wednesday look due
        var friday = FirstMonday.AddDays(4);
        var before = DateTime.UtcNow;
        await ConfigureAsync(enabled: true, DayOfWeek.Wednesday);
        (await _settings.FindReportScheduleChangedAtAsync()).ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(before);
        await WithUnitOfWorkAsync(() => GetRequiredService<ISettingManager>().SetGlobalAsync(
            SettingsConstants.OffHoursAccess.ReportScheduleChangedAt, friday.ToString("O")));

        await RunAtAsync(friday.AddMinutes(5));
        _sent.ShouldBeEmpty();

        await RunAtAsync(FirstMonday.AddDays(9));
        _sent.Single().Subject.ShouldContain("Jul 6 - Jul 15");
    }

    [Fact]
    public async Task Should_Retry_A_Failed_Report()
    {
        await ConfigureAsync(enabled: true);
        await RunAtAsync(FirstMonday);

        _status = HttpStatusCode.ServiceUnavailable;
        await RunAtAsync(SecondMonday);
        _status = HttpStatusCode.Created;
        await RunAtAsync(SecondMonday.AddMinutes(5));
        await RunAtAsync(SecondMonday.AddMinutes(10));

        _sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Should_Not_Send_When_Disabled_Or_Immediately_After_Enabling()
    {
        await ConfigureAsync(enabled: false);
        await RunAtAsync(FirstMonday);
        await RunAtAsync(SecondMonday);

        await ConfigureAsync(enabled: true);
        await RunAtAsync(SecondMonday.AddHours(1));
        _sent.ShouldBeEmpty();

        await RunAtAsync(SecondMonday.AddDays(7));
        _sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Send_On_Schedule_From_Localhost_But_Allow_A_Test()
    {
        await ConfigureAsync(enabled: true);

        (await _settings.FindReportScheduleChangedAtAsync()).ShouldBeNull();
        await RunAtAsync(FirstMonday, "http://localhost:44342");
        await RunAtAsync(SecondMonday, "http://localhost:44342");
        _sent.ShouldBeEmpty();

        (await CreateService("http://localhost:44342").SendTestAsync()).ShouldBeTrue();
        _sent.Single().Subject.ShouldContain("test send");
        (await _settings.FindReportedUntilAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Report_Only_Periods_That_Ended_Within_The_Week()
    {
        await ConfigureAsync(enabled: true);
        var before = await AddLogAsync("Before", FirstMonday.AddHours(-10), Guid.NewGuid(), "Tenant A");
        var during = await AddLogAsync("During", FirstMonday.AddHours(14), Guid.NewGuid(), "Tenant B");
        var hostUser = await AddLogAsync("Host <admin>", FirstMonday.AddDays(5), null, null);
        var after = await AddLogAsync("After", SecondMonday.AddHours(14), Guid.NewGuid(), "Tenant C");

        await RunAtAsync(FirstMonday);
        await RunAtAsync(SecondMonday);

        var body = _sent.Single().Body;
        body.ShouldContain(during);
        body.ShouldContain("Tenant B");
        body.ShouldContain(WebUtility.HtmlEncode(hostUser));
        body.ShouldNotContain(hostUser);
        body.ShouldNotContain(before);
        body.ShouldNotContain(after);
        body.ShouldNotContain("203.0.113.7");
        body.ShouldContain("https://uat-unity.example.com/");
    }

    [Theory]
    [InlineData("2026-07-06T14:59:59Z", "2026-06-29T15:00:00Z")]
    [InlineData("2026-07-06T15:00:00Z", "2026-07-06T15:00:00Z")]
    [InlineData("2026-07-12T23:00:00Z", "2026-07-06T15:00:00Z")]
    public async Task Should_Find_The_Latest_Scheduled_Time(string now, string expected)
    {
        await ConfigureAsync(enabled: true);

        (await _settings.GetAsync()).GetLatestReportTime(DateTime.Parse(now).ToUniversalTime())
            .ShouldBe(DateTime.Parse(expected).ToUniversalTime());
    }

    private Task ConfigureAsync(bool enabled, DayOfWeek reportDay = DayOfWeek.Monday)
    {
        return WithUnitOfWorkAsync(() => _settings.UpdateAsync(new OffHoursAccessSettings(
            true,
            OffHoursAccessSettingsManager.CreateSchedule(new(6, 0), new(18, 0), [DayOfWeek.Monday, DayOfWeek.Tuesday]),
            enabled,
            reportDay,
            new TimeOnly(8, 0),
            ["a@example.com", "b@example.com"])));
    }

    private async Task RunAtAsync(DateTime utcTime, string siteUrl = "https://uat-unity.example.com/")
    {
        _clock.Now.Returns(utcTime);
        await CreateService(siteUrl).SendIfDueAsync();
    }

    private OffHoursAccessReportService CreateService(string siteUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["App:SelfUrl"] = siteUrl })
            .Build();
        return new OffHoursAccessReportService(
            _settings,
            GetRequiredService<IOffHoursAccessLogRepository>(),
            GetRequiredService<OffHoursAccessReportBuilder>(),
            _emails,
            configuration,
            GetRequiredService<IDataFilter>(),
            _clock,
            NullLogger<OffHoursAccessReportService>.Instance);
    }

    private async Task<string> AddLogAsync(string userName, DateTime time, Guid? tenantId, string? tenantName)
    {
        var schedule = (await _settings.GetAsync()).RegularHours;
        var activity = new OffHoursActivity(Guid.NewGuid(), userName, tenantId, tenantName,
            schedule.GetOffHoursPeriod(time)!.Value, schedule, time, time, 1, "203.0.113.7");
        await WithUnitOfWorkAsync(() => GetRequiredService<IOffHoursAccessLogRepository>()
            .InsertAsync(new OffHoursAccessLog(Guid.NewGuid(), activity)));
        return userName;
    }
}
