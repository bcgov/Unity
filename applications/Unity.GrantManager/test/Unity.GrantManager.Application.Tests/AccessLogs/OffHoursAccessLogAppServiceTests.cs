using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Unity.GrantManager.AccessLogs;

public class OffHoursAccessLogAppServiceTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
{
    // Monday 2026-07-06 at 10:00pm Pacific
    private static readonly DateTime Evening = new(2026, 7, 7, 5, 0, 0, DateTimeKind.Utc);

    private static readonly RegularHoursSchedule Schedule =
        OffHoursAccessSettingsManager.CreateSchedule(new(6, 0), new(18, 0), [DayOfWeek.Monday, DayOfWeek.Tuesday]);

    [Fact]
    public async Task Should_List_All_Tenants_With_Pacific_Times()
    {
        await AddLogsAsync();

        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
        {
            var result = await GetListAsync(new GetOffHoursAccessLogsInput());

            result.ShouldBe(["Carol", "Bob", "Alice"]);
        }

        var alice = (await GetRequiredService<IOffHoursAccessLogAppService>()
            .GetListAsync(new GetOffHoursAccessLogsInput { Filter = "alice" })).Items.Single();
        alice.FirstSeen.ShouldBe("2026-07-06 10:00 PM (PCT)");
        alice.PeriodStart.ShouldBe("2026-07-06 6:00 PM (PCT)");
        alice.PeriodEnd.ShouldBe("2026-07-07 6:00 AM (PCT)");
    }

    [Fact]
    public async Task Should_Filter_Sort_And_Page()
    {
        await AddLogsAsync();

        (await GetListAsync(new() { Filter = "FORESTRY" })).ShouldBe(["Bob"]);
        (await GetListAsync(new() { FromDate = new(2026, 7, 7), ToDate = new(2026, 7, 7) })).ShouldBe(["Bob"]);
        (await GetListAsync(new() { ToDate = new(2026, 7, 6) })).ShouldBe(["Alice"]);
        (await GetListAsync(new() { Sorting = "userName asc" })).ShouldBe(["Alice", "Bob", "Carol"]);
        (await GetListAsync(new() { Sorting = "userName asc", SkipCount = 1, MaxResultCount = 1 })).ShouldBe(["Bob"]);
        (await GetListAsync(new() { Sorting = "unknown); desc" })).ShouldBe(["Carol", "Bob", "Alice"]);
    }

    [Fact]
    public async Task Should_Delete_Only_Old_Records()
    {
        await AddLogsAsync();

        using (GetRequiredService<IDataFilter>().Disable<IMultiTenant>())
        {
            var deleted = await WithUnitOfWorkAsync(() => GetRequiredService<IOffHoursAccessLogRepository>()
                .DeleteOlderThanAsync(Evening.AddDays(1), TestContext.Current.CancellationToken));
            deleted.ShouldBe(1);
        }

        (await GetListAsync(new())).ShouldBe(["Carol", "Bob"]);
    }

    private async Task<string[]> GetListAsync(GetOffHoursAccessLogsInput input)
    {
        var result = await GetRequiredService<IOffHoursAccessLogAppService>().GetListAsync(input);
        return result.Items.Select(log => log.UserName).ToArray();
    }

    private async Task AddLogsAsync()
    {
        await AddLogAsync("Alice", Evening, Guid.NewGuid(), "Tourism");
        await AddLogAsync("Bob", Evening.AddDays(1), Guid.NewGuid(), "Forestry");
        await AddLogAsync("Carol", Evening.AddDays(2), null, null);
    }

    private Task AddLogAsync(string userName, DateTime time, Guid? tenantId, string? tenantName)
    {
        var activity = new OffHoursActivity(Guid.NewGuid(), userName, tenantId, tenantName,
            Schedule.GetOffHoursPeriod(time)!.Value, Schedule, time, time, 1, "203.0.113.7");
        return WithUnitOfWorkAsync(() => GetRequiredService<IOffHoursAccessLogRepository>()
            .InsertAsync(new OffHoursAccessLog(Guid.NewGuid(), activity)));
    }
}
