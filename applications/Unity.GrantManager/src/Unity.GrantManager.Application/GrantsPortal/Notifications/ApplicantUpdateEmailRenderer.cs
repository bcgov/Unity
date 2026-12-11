using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Unity.GrantManager.Events;
using Unity.Modules.Shared.Utils;

namespace Unity.GrantManager.GrantsPortal.Notifications;

public static class ApplicantUpdateEmailRenderer
{
    public static string Render(string baseUrl, Guid tenantId, Guid applicantId, string displayId,
        string applicantName, DateTime updatedAtUtc, ApplicantUpdateDetails details) =>
        Render(baseUrl, tenantId, applicantId, displayId, applicantName, updatedAtUtc, [details]);

    public static string Render(string baseUrl, Guid tenantId, Guid applicantId, string displayId,
        string applicantName, DateTime updatedAtUtc,         IReadOnlyList<ApplicantUpdateDetails> changes)
    {
        var link = QueryHelpers.AddQueryString($"{baseUrl.TrimEnd('/')}/GrantApplicants/Details",
            new Dictionary<string, string?>
            {
                ["ApplicantId"] = applicantId.ToString(),
                ["TenantId"] = tenantId.ToString()
            });
        var timestamp = DateTimeExtensions.FormatPacificTime(updatedAtUtc);

        var body = new StringBuilder("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:22px;color:#25364a;\">");
        body.Append($"<p style=\"margin:0 0 8px;\"><strong>Applicant name:</strong> {Encode(applicantName)}</p>");
        body.Append($"<p style=\"margin:0 0 8px;\"><strong>Applicant ID:</strong> <a href=\"{Encode(link)}\" style=\"color:#234075;text-decoration:underline;\">{Encode(string.IsNullOrWhiteSpace(displayId) ? applicantName : displayId)}</a></p>");
        body.Append($"<p style=\"margin:0 0 8px;\"><strong>Date and time of update:</strong> {Encode(timestamp)}</p>");
        var updateTypes = string.Join(", ", changes.Select(change => change.UpdateType).Distinct());
        body.Append($"<p style=\"margin:0 0 16px;\"><strong>Type of update:</strong> {Encode(updateTypes)}</p>");
        foreach (var details in changes)
        {
            body.Append($"<h3 style=\"margin:24px 0 10px;padding:10px 12px;background-color:{(details.IsDeletion ? "#fff1f0" : "#eaf3ed")};color:{(details.IsDeletion ? "#a12b26" : "#23613b")};font-size:16px;line-height:24px;border-radius:4px;\">{Encode(details.UpdateType)} - {(details.IsDeletion ? "Deletion" : "Update")}</h3>");
            AppendDetails(body, details);
        }
        var notificationDetails = body.Append("</div>").ToString();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["applicant_name"] = Encode(applicantName),
            ["applicant_id"] = Encode(displayId),
            ["applicant_profile_url"] = Encode(link),
            ["update_datetime"] = Encode(timestamp),
            ["update_types"] = Encode(updateTypes),
            ["change_action"] = changes.All(change => change.IsDeletion) ? "Deletion" : "Update",
            ["notification_details"] = notificationDetails
        };
        return ScheduledNotificationHelper.RenderTemplate(ApplicantUpdateEmailTemplate.Body, values);
    }

    private static void AppendDetails(StringBuilder body, ApplicantUpdateDetails details)
    {
        body.Append("<table width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%;border-collapse:collapse;border:1px solid #dce4eb;font-size:13px;line-height:20px;table-layout:fixed;overflow-wrap:anywhere;\"><thead><tr><th scope=\"col\" style=\"padding:10px;text-align:left;background-color:#234075;color:#ffffff;\">Field name</th>");
        body.Append(details.IsComparison
            ? "<th scope=\"col\" style=\"padding:10px;text-align:left;background-color:#234075;color:#ffffff;\">Previous value</th><th scope=\"col\" style=\"padding:10px;text-align:left;background-color:#234075;color:#ffffff;\">New value</th>"
            : "<th scope=\"col\" style=\"padding:10px;text-align:left;background-color:#234075;color:#ffffff;\">Value</th>");
        body.Append("</tr></thead><tbody>");
        foreach (var field in details.Fields)
        {
            body.Append($"<tr><th scope=\"row\" style=\"padding:10px;text-align:left;vertical-align:top;background-color:#f8fafc;border-bottom:1px solid #dce4eb;\">{Encode(field.Name)}</th>");
            if (details.IsComparison)
            {
                body.Append($"<td style=\"padding:10px;vertical-align:top;color:#526b84;border-bottom:1px solid #dce4eb;\">{EncodeValue(field.PreviousValue)}</td>");
            }
            body.Append($"<td style=\"padding:10px;vertical-align:top;{(details.IsComparison ? "background-color:#edf7ef;color:#23613b;" : "")}border-bottom:1px solid #dce4eb;\">{EncodeValue(field.Value)}</td></tr>");
        }
        body.Append("</tbody></table>");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
    private static string EncodeValue(string? value) => Encode(string.IsNullOrWhiteSpace(value) ? "Not provided" : value);
}
