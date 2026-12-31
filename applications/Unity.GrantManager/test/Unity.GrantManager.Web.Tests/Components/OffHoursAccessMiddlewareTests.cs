using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Unity.GrantManager.AccessLogs;
using Unity.GrantManager.Web.Middleware;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Users;
using Xunit;

namespace Unity.GrantManager.Components;

public class OffHoursAccessMiddlewareTests
{
    // Monday 2026-07-06 at 10:00pm and 10:00am Pacific
    private static readonly DateTime Evening = new(2026, 7, 7, 5, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Morning = new(2026, 7, 6, 17, 0, 0, DateTimeKind.Utc);

    private readonly OffHoursActivityBuffer _buffer = new();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly ICurrentTenant _tenant = Substitute.For<ICurrentTenant>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();

    public OffHoursAccessMiddlewareTests()
    {
        _buffer.SetSchedule(OffHoursAccessSettingsManager.CreateSchedule(new(6, 0), new(18, 0), [DayOfWeek.Monday]));
        _user.Id.Returns(_userId);
        _user.FindClaim("DisplayName").Returns(new Claim("DisplayName", "Test User"));
        _tenant.Id.Returns(_tenantId);
        _tenant.Name.Returns("Tenant");
        _clock.Now.Returns(Evening);
    }

    [Fact]
    public async Task Should_Collect_Off_Hours_Request()
    {
        await InvokeAsync("/GrantApplications");

        var activity = _buffer.TakeAll().Single();
        activity.UserId.ShouldBe(_userId);
        activity.UserName.ShouldBe("Test User");
        activity.TenantId.ShouldBe(_tenantId);
        activity.TenantName.ShouldBe("Tenant");
        activity.FirstSeen.ShouldBe(Evening);
        activity.RequestCount.ShouldBe(1);
        activity.ClientIpAddress.ShouldBe("203.0.113.7");
    }

    [Fact]
    public async Task Should_Not_Collect_Request_Within_Regular_Hours()
    {
        _clock.Now.Returns(Morning);

        await InvokeAsync("/GrantApplications");

        _buffer.TakeAll().ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Not_Collect_Anonymous_Request()
    {
        _user.Id.Returns((Guid?)null);

        await InvokeAsync("/GrantApplications");

        _buffer.TakeAll().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/signalr/notifications/negotiate")]
    [InlineData("/healthz/live")]
    [InlineData("/metrics")]
    [InlineData("/Error")]
    public async Task Should_Not_Collect_Background_Requests(string path)
    {
        await InvokeAsync(path);

        _buffer.TakeAll().ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Continue_When_Collecting_Fails()
    {
        _clock.Now.Returns(_ => throw new InvalidOperationException());

        await InvokeAsync("/GrantApplications");

        _buffer.TakeAll().ShouldBeEmpty();
    }

    private async Task InvokeAsync(string path)
    {
        var called = false;
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.7");
        var middleware = new OffHoursAccessMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }, _buffer, _clock, NullLogger<OffHoursAccessMiddleware>.Instance);

        await middleware.InvokeAsync(context, _user, _tenant);

        called.ShouldBeTrue();
    }
}
