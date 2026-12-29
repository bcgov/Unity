using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using Unity.GrantManager.Localization;
using Unity.Modules.Shared.Utils;
using Volo.Abp.DependencyInjection;

namespace Unity.GrantManager.AccessLogs;

public record OffHoursAccessReportContext(
    string EnvironmentName,
    Uri? SiteUrl,
    DateTime From,
    DateTime To,
    RegularHoursSchedule RegularHours,
    bool IsTest);

public record OffHoursAccessReport(string Subject, string Body);

/// <summary>
/// Writes the off-hours access report email. IP addresses are deliberately left out.
/// </summary>
public class OffHoursAccessReportBuilder(IStringLocalizer<GrantManagerResource> localizer) : ITransientDependency
{
    private const string CellStyle = "border:1px solid #ccc;padding:4px 8px;text-align:left;";

    public virtual OffHoursAccessReport Build(OffHoursAccessReportContext context, IReadOnlyCollection<OffHoursAccessLog> logs)
    {
        var body = new StringBuilder();
        body.Append("<html><body style='font-family:Arial,sans-serif;font-size:14px;'>");
        body.Append($"<h2>{Text("OffHoursReport:Title")}</h2>");
        if (context.IsTest)
        {
            body.Append($"<p><strong>{Text("OffHoursReport:TestNote")}</strong></p>");
        }

        AppendSummary(body, context, logs);
        AppendTenants(body, logs);

        body.Append($"<p style='font-size:12px;color:#666;'>{Text("OffHoursReport:RequestsNote")}<br/>{Text("OffHoursReport:DoNotReply")}</p>");
        body.Append("</body></html>");

        return new OffHoursAccessReport(BuildSubject(context), body.ToString());
    }

    private string BuildSubject(OffHoursAccessReportContext context)
    {
        var title = localizer[context.IsTest ? "OffHoursReport:TestSubject" : "OffHoursReport:Subject"].Value;
        var subject = $"[{context.EnvironmentName}] {title}, {FormatDate(context.From)} - {FormatDate(context.To)}";
        return context.SiteUrl == null ? subject : $"{subject} ({context.SiteUrl.Host})";
    }

    private void AppendSummary(StringBuilder body, OffHoursAccessReportContext context, IReadOnlyCollection<OffHoursAccessLog> logs)
    {
        var hours = context.RegularHours;
        var days = string.Join(", ", hours.WorkingDays.Select(day => CultureInfo.InvariantCulture.DateTimeFormat.GetDayName(day)));

        body.Append("<p>");
        AppendLine(body, "OffHoursReport:Environment", context.EnvironmentName);
        if (context.SiteUrl != null)
        {
            var url = Encode(context.SiteUrl.AbsoluteUri);
            body.Append($"<strong>{Text("OffHoursReport:Site")}:</strong> <a href=\"{url}\">{url}</a><br/>");
        }

        AppendLine(body, "OffHoursReport:ReportingPeriod",
            $"{DateTimeExtensions.FormatPacificTime(context.From)} - {DateTimeExtensions.FormatPacificTime(context.To)}");
        AppendLine(body, "OffHoursReport:RegularHours", $"{FormatTime(hours.Start)} - {FormatTime(hours.End)}, {days}");
        AppendLine(body, "OffHoursReport:UserCount",
            logs.Select(log => (log.TenantId, log.UserId)).Distinct().Count().ToString(CultureInfo.InvariantCulture));
        body.Append("</p>");
    }

    private void AppendTenants(StringBuilder body, IReadOnlyCollection<OffHoursAccessLog> logs)
    {
        if (logs.Count == 0)
        {
            body.Append($"<p>{Text("OffHoursReport:NoActivity")}</p>");
            return;
        }

        var tenants = logs
            .GroupBy(log => log.TenantId)
            .Select(group => (Name: GetTenantName(group.Key, group), Logs: group))
            .OrderBy(tenant => tenant.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var (name, tenantLogs) in tenants)
        {
            body.Append($"<h3>{Encode(name)}</h3><table style='border-collapse:collapse;'><tr>");
            foreach (var header in new[] { "User", "FirstSeen", "LastSeen", "Requests" })
            {
                body.Append($"<th style='{CellStyle}background:#eee;'>{Text($"OffHoursReport:{header}")}</th>");
            }

            body.Append("</tr>");
            foreach (var log in tenantLogs.OrderBy(log => log.UserName, StringComparer.OrdinalIgnoreCase).ThenBy(log => log.PeriodStart))
            {
                body.Append("<tr>");
                AppendCell(body, log.UserName);
                AppendCell(body, DateTimeExtensions.FormatPacificTime(log.FirstSeen));
                AppendCell(body, DateTimeExtensions.FormatPacificTime(log.LastSeen));
                AppendCell(body, log.RequestCount.ToString("N0", CultureInfo.InvariantCulture));
                body.Append("</tr>");
            }

            body.Append("</table>");
        }
    }

    private string GetTenantName(Guid? tenantId, IEnumerable<OffHoursAccessLog> logs)
    {
        return tenantId == null
            ? localizer["OffHoursReport:Host"]
            : logs.OrderByDescending(log => log.LastSeen).Select(log => log.TenantName).FirstOrDefault(name => !string.IsNullOrEmpty(name))
                ?? tenantId.Value.ToString();
    }

    private void AppendLine(StringBuilder body, string labelKey, string value)
    {
        body.Append($"<strong>{Text(labelKey)}:</strong> {Encode(value)}<br/>");
    }

    private static void AppendCell(StringBuilder body, string value)
    {
        body.Append($"<td style='{CellStyle}'>{Encode(value)}</td>");
    }

    private string Text(string key) => Encode(localizer[key].Value);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string FormatDate(DateTime utcTime)
    {
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcTime, DateTimeKind.Utc), DateTimeExtensions.PacificTimeZone)
            .ToString("MMM d", CultureInfo.InvariantCulture);
    }

    private static string FormatTime(TimeOnly time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
