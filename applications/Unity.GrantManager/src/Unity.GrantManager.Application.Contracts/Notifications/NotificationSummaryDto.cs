using System;
using Unity.Notifications.Emails;
using Volo.Abp.Application.Dtos;

namespace Unity.GrantManager.Notifications;

public class NotificationSummaryDto : EntityDto<Guid>
{
    public Guid ApplicationId { get; set; }
    public Guid ApplicantId { get; set; }
    public string SubmissionReferenceNo { get; set; } = string.Empty;
    public string ApplicantName { get; set; } = string.Empty;
    public DateTime? SentDateTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string ToAddress { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public RecipientType? Recipient { get; set; }
    public EmailType? EmailType { get; set; }
    public string EmailTypeText { get; set; } = string.Empty;
    public EmailClassification? Classification { get; set; }
    // Localized label; empty for legacy rows that predate the Classification column.
    public string ClassificationText { get; set; } = string.Empty;
}
