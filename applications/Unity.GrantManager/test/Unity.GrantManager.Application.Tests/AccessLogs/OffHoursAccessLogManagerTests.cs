using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Unity.GrantManager.AccessLogs;

public class OffHoursAccessLogManagerTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
{
    // Monday 2026-07-06 at 10:00pm Pacific
    private static readonly DateTime Evening = new(2026, 7, 7, 5, 0, 0, DateTimeKind.Utc);

    private static readonly RegularHoursSchedule Schedule =
        OffHoursAccessSettingsManager.CreateSchedule(new(6, 0), new(18, 0), [DayOfWeek.Monday, DayOfWeek.Tuesday]);

    [Fact]
    public async Task Should_Keep_One_Record_Per_User_Tenant_And_Period()
    {
        var buffer = GetRequiredService<OffHoursActivityBuffer>();
        var manager = GetRequiredService<OffHoursAccessLogManager>();
        var user = Guid.NewGuid();
        var tenant = Guid.NewGuid();

        buffer.Add(CreateActivity(user, tenant, Evening, "10.0.0.1"));
        buffer.Add(CreateActivity(user, tenant, Evening.AddMinutes(5), "10.0.0.2"));
        await manager.SaveCollectedAsync(TestContext.Current.CancellationToken);
        buffer.Add(CreateActivity(user, tenant, Evening.AddHours(1), "10.0.0.3"));
        buffer.Add(CreateActivity(user, tenant, Evening.AddDays(1), "10.0.0.4"));
        buffer.Add(CreateActivity(user, null, Evening, "10.0.0.5"));
        await manager.SaveCollectedAsync(TestContext.Current.CancellationToken);
        buffer.Add(CreateActivity(user, null, Evening.AddMinutes(1), "10.0.0.6"));
        await manager.SaveCollectedAsync(TestContext.Current.CancellationToken);

        var logs = await GetLogsAsync(user);
        logs.Count.ShouldBe(3);

        var first = logs.Single(x => x.TenantId == tenant && x.FirstSeen == Evening);
        first.RequestCount.ShouldBe(3);
        first.LastSeen.ShouldBe(Evening.AddHours(1));
        first.ClientIpAddress.ShouldBe("10.0.0.3");
        first.PeriodStart.ShouldBe(new DateTime(2026, 7, 7, 1, 0, 0, DateTimeKind.Utc));
        first.PeriodEnd.ShouldBe(new DateTime(2026, 7, 7, 13, 0, 0, DateTimeKind.Utc));
        first.RegularHoursStart.ShouldBe(new TimeOnly(6, 0));
        first.RegularHoursEnd.ShouldBe(new TimeOnly(18, 0));
        first.WorkingDays.ShouldBe("Monday,Tuesday");

        logs.Single(x => x.TenantId == null).RequestCount.ShouldBe(2);
    }

    [Fact]
    public async Task Should_Keep_Activity_When_Saving_Fails()
    {
        var repository = Substitute.For<IOffHoursAccessLogRepository>();
        repository.TryAddToExistingAsync(Arg.Any<OffHoursActivity>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        var buffer = new OffHoursActivityBuffer();
        var activity = CreateActivity(Guid.NewGuid(), null, Evening, null);
        buffer.Add(activity);

        await CreateManager(buffer, repository).SaveCollectedAsync(TestContext.Current.CancellationToken);

        buffer.TakeAll().ShouldBe([activity]);
    }

    [Fact]
    public async Task Should_Update_The_Record_When_Another_Server_Creates_It_First()
    {
        var repository = Substitute.For<IOffHoursAccessLogRepository>();
        repository.TryAddToExistingAsync(Arg.Any<OffHoursActivity>(), Arg.Any<CancellationToken>()).Returns(false, true);
        repository.InsertAsync(Arg.Any<OffHoursAccessLog>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Duplicate key"));
        var buffer = new OffHoursActivityBuffer();
        buffer.Add(CreateActivity(Guid.NewGuid(), null, Evening, null));

        await CreateManager(buffer, repository).SaveCollectedAsync(TestContext.Current.CancellationToken);

        await repository.Received(2).TryAddToExistingAsync(Arg.Any<OffHoursActivity>(), Arg.Any<CancellationToken>());
        buffer.TakeAll().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Should_Collect_Only_When_Recording_Is_Enabled(bool enabled)
    {
        var buffer = GetRequiredService<OffHoursActivityBuffer>();
        await WithUnitOfWorkAsync(() => GetRequiredService<OffHoursAccessSettingsManager>().UpdateAsync(
            new OffHoursAccessSettings(enabled, Schedule, false, DayOfWeek.Monday, new(8, 0), ["a@example.com"])));

        await GetRequiredService<OffHoursAccessLogManager>().RefreshScheduleAsync();

        buffer.FindOffHoursPeriod(Evening).HasValue.ShouldBe(enabled);
        buffer.FindOffHoursPeriod(Evening.AddHours(12)).HasValue.ShouldBeFalse();
    }

    private OffHoursAccessLogManager CreateManager(OffHoursActivityBuffer buffer, IOffHoursAccessLogRepository repository)
    {
        return new OffHoursAccessLogManager(
            buffer,
            GetRequiredService<OffHoursAccessSettingsManager>(),
            repository,
            GetRequiredService<IUnitOfWorkManager>(),
            GetRequiredService<IDataFilter>())
        {
            LazyServiceProvider = GetRequiredService<Volo.Abp.DependencyInjection.IAbpLazyServiceProvider>()
        };
    }

    private async Task<List<OffHoursAccessLog>> GetLogsAsync(Guid userId)
    {
        using (GetRequiredService<IDataFilter>().Disable<IMultiTenant>())
        {
            return await WithUnitOfWorkAsync(() =>
                GetRequiredService<IOffHoursAccessLogRepository>().GetListAsync(x => x.UserId == userId));
        }
    }

    private static OffHoursActivity CreateActivity(Guid userId, Guid? tenantId, DateTime time, string? ipAddress)
    {
        return new OffHoursActivity(userId, "Test User", tenantId, null,
            Schedule.GetOffHoursPeriod(time)!.Value, Schedule, time, time, 1, ipAddress);
    }
}
