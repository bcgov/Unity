using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Unity.GrantManager.AccessLogs;
using Unity.GrantManager.Web.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Unity.GrantManager.Web.Middleware;

/// <summary>
/// Notes which signed-in users are active outside regular hours. Must run after authentication and
/// tenant resolution.
/// </summary>
public class OffHoursAccessMiddleware(
    RequestDelegate next,
    OffHoursActivityBuffer buffer,
    IClock clock,
    ILogger<OffHoursAccessMiddleware> logger)
{
    // Requests that an idle open tab or the platform makes, and the internal re-run of failed requests
    private static readonly PathString[] IgnoredPaths = ["/signalr", "/healthz", "/metrics", "/Error"];

    public async Task InvokeAsync(HttpContext context, ICurrentUser currentUser, ICurrentTenant currentTenant)
    {
        try
        {
            Collect(context, currentUser, currentTenant);
        }
        catch (Exception ex)
        {
            // Access logging must never break the request
            logger.LogWarning(ex, "Off-hours activity could not be collected.");
        }

        await next(context);
    }

    private void Collect(HttpContext context, ICurrentUser currentUser, ICurrentTenant currentTenant)
    {
        if (currentUser.Id is not { } userId
            || Array.Exists(IgnoredPaths, path => context.Request.Path.StartsWithSegments(path)))
        {
            return;
        }

        var now = clock.Now;
        if (buffer.FindOffHoursPeriod(now) is not { } match)
        {
            return;
        }

        var remoteIp = context.Connection.RemoteIpAddress;
        buffer.Add(new OffHoursActivity(
            userId,
            GetUserName(currentUser, userId),
            currentTenant.Id == Guid.Empty ? null : currentTenant.Id,
            currentTenant.Name,
            match.Period,
            match.Schedule,
            now,
            now,
            1,
            remoteIp is { IsIPv4MappedToIPv6: true } ? remoteIp.MapToIPv4().ToString() : remoteIp?.ToString()));
    }

    // The user name claim is an opaque identifier for IDIR accounts, so prefer the readable ones
    private static string GetUserName(ICurrentUser currentUser, Guid userId)
    {
        string?[] names =
        [
            currentUser.FindClaimValue("DisplayName"),
            currentUser.FindClaimValue(UnityClaimsTypes.IDirUsername),
            currentUser.UserName
        ];
        return names.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? userId.ToString();
    }
}
