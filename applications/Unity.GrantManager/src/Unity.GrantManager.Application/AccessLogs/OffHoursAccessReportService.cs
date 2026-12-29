using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Unity.Notifications.EmailNotifications;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// Emails the off-hours access of all tenants to the configured recipients.
/// </summary>
public class OffHoursAccessReportService(
    OffHoursAccessSettingsManager settingsManager,
    IOffHoursAccessLogRepository repository,
    OffHoursAccessReportBuilder reportBuilder,
    IEmailNotificationService emailNotificationService,
    IConfiguration configuration,
    IDataFilter dataFilter,
    IClock clock,
    ILogger<OffHoursAccessReportService> logger) : ITransientDependency
{
    private const string FromAddress = "NoReply@gov.bc.ca";

    /// <summary>
    /// Sends the weekly report when it is due. A report that was missed or could not be sent stays due,
    /// and covers everything since the last one.
    /// </summary>
    public virtual async Task SendIfDueAsync()
    {
        var siteUrl = GetSiteUrl();
        if (siteUrl?.IsLoopback == true)
        {
            // Developer machines must not email the support team on a schedule
            return;
        }

        var settings = await settingsManager.GetAsync();
        var dueTime = settings.GetLatestReportTime(clock.Now);
        var reportedUntil = await settingsManager.FindReportedUntilAsync();
        if (reportedUntil >= dueTime)
        {
            return;
        }

        // The first report waits for its scheduled time, and so does the next one after reports were turned off
        if (settings.WeeklyReportEnabled && reportedUntil is { } from)
        {
            if (dueTime <= await settingsManager.FindReportScheduleChangedAtAsync())
            {
                // The new day and time only apply from now on. The next report covers everything since the last one.
                return;
            }

            var logs = await GetLogsAsync(log => log.PeriodEnd > from && log.PeriodEnd <= dueTime);
            if (!await SendAsync(settings, logs, from, dueTime, siteUrl, isTest: false))
            {
                logger.LogWarning("The off-hours access report due at {DueTime:u} could not be sent and will be retried.", dueTime);
                return;
            }
        }

        await settingsManager.SetReportedUntilAsync(dueTime);
    }

    /// <summary>
    /// Sends the last 7 days, including the current period, without affecting the schedule.
    /// </summary>
    public virtual async Task<bool> SendTestAsync()
    {
        var settings = await settingsManager.GetAsync();
        var to = clock.Now;
        var from = to.AddDays(-7);
        var logs = await GetLogsAsync(log => log.PeriodEnd > from);

        return await SendAsync(settings, logs, from, to, GetSiteUrl(), isTest: true);
    }

    private async Task<List<OffHoursAccessLog>> GetLogsAsync(Expression<Func<OffHoursAccessLog, bool>> filter)
    {
        using (dataFilter.Disable<IMultiTenant>())
        {
            return await repository.GetListAsync(filter);
        }
    }

    private async Task<bool> SendAsync(
        OffHoursAccessSettings settings,
        List<OffHoursAccessLog> logs,
        DateTime from,
        DateTime to,
        Uri? siteUrl,
        bool isTest)
    {
        var report = reportBuilder.Build(new OffHoursAccessReportContext(
            GetEnvironmentName(), siteUrl, from, to, settings.RegularHours, isTest), logs);

        using var response = await emailNotificationService.SendEmailNotification(
            new EmailMessageParams(string.Join(",", settings.ReportRecipients), report.Body, report.Subject, FromAddress, ""),
            "html");

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Sending the off-hours access report failed with status {StatusCode}.", response.StatusCode);
        }

        return response.IsSuccessStatusCode;
    }

    private Uri? GetSiteUrl()
    {
        return Uri.TryCreate(configuration["App:SelfUrl"]?.Trim(), UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
                ? url
                : null;
    }

    // .NET treats an unset environment name as production
    private static string GetEnvironmentName()
    {
        var name = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        return string.IsNullOrWhiteSpace(name) ? "Production" : name;
    }
}
