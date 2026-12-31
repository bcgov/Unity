using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Unity.GrantManager.AccessLogs;

public class OffHoursAccessSettingsManagerTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
{
    [Fact]
    public async Task Should_Return_Defaults_When_Not_Configured()
    {
        var settings = await GetRequiredService<OffHoursAccessSettingsManager>().GetAsync();

        settings.RecordingEnabled.ShouldBeTrue();
        settings.WeeklyReportEnabled.ShouldBeTrue();
        settings.RegularHours.Start.ShouldBe(new TimeOnly(6, 0));
        settings.RegularHours.End.ShouldBe(new TimeOnly(18, 0));
        settings.RegularHours.WorkingDays.Count.ShouldBe(5);
        settings.RegularHours.WorkingDays.ShouldNotContain(DayOfWeek.Saturday);
        settings.RegularHours.WorkingDays.ShouldNotContain(DayOfWeek.Sunday);
        settings.ReportDay.ShouldBe(DayOfWeek.Monday);
        settings.ReportTime.ShouldBe(new TimeOnly(8, 0));
        settings.ReportRecipients.ShouldBe(["grantmanagementsupport@gov.bc.ca"]);
    }

    [Fact]
    public async Task Should_Apply_Saved_Settings_To_Every_Tenant()
    {
        var manager = GetRequiredService<OffHoursAccessSettingsManager>();

        await WithUnitOfWorkAsync(() => manager.UpdateAsync(new OffHoursAccessSettings(
            true,
            OffHoursAccessSettingsManager.CreateSchedule(new(5, 0), new(17, 0), [DayOfWeek.Tuesday, DayOfWeek.Saturday]),
            false,
            DayOfWeek.Friday,
            new TimeOnly(13, 30),
            ["first@example.com", "second@example.com"])));

        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
        {
            var settings = await manager.GetAsync();
            settings.RecordingEnabled.ShouldBeTrue();
            settings.RegularHours.Start.ShouldBe(new TimeOnly(5, 0));
            settings.RegularHours.End.ShouldBe(new TimeOnly(17, 0));
            settings.RegularHours.WorkingDays.ShouldBe([DayOfWeek.Tuesday, DayOfWeek.Saturday]);
            settings.WeeklyReportEnabled.ShouldBeFalse();
            settings.ReportDay.ShouldBe(DayOfWeek.Friday);
            settings.ReportTime.ShouldBe(new TimeOnly(13, 30));
            settings.ReportRecipients.ShouldBe(["first@example.com", "second@example.com"]);
        }
    }

    [Fact]
    public void Should_Split_And_Deduplicate_Recipients()
    {
        OffHoursAccessSettingsManager.ParseRecipients(" a@example.com; b@example.com,A@example.com ;")
            .ShouldBe(["a@example.com", "b@example.com"]);
    }

    [Theory]
    [InlineData(null, GrantManagerDomainErrorCodes.OffHoursReportRecipientRequired)]
    [InlineData(" ; ", GrantManagerDomainErrorCodes.OffHoursReportRecipientRequired)]
    [InlineData("a@example.com; nope", GrantManagerDomainErrorCodes.OffHoursReportRecipientInvalid)]
    [InlineData("Someone <a@example.com>", GrantManagerDomainErrorCodes.OffHoursReportRecipientInvalid)]
    public void Should_Reject_Invalid_Recipients(string? recipients, string expectedCode)
    {
        Should.Throw<BusinessException>(() => OffHoursAccessSettingsManager.ParseRecipients(recipients))
            .Code.ShouldBe(expectedCode);
    }
}
