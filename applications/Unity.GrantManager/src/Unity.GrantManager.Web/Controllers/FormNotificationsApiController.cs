using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Events;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Notifications.Email;
using Unity.Notifications.EmailGroups;
using Unity.Notifications.EmailNotifications;
using Unity.Notifications.Emails;
using Unity.Notifications.Permissions;
using Unity.Notifications.Templates;
using Unity.Payments.Codes;
using Unity.Payments.Enums;
using Volo.Abp.Identity.Integration;
using Volo.Abp.Users;

namespace Unity.GrantManager.Web.Controllers
{
    [Route("api/form-notifications")]
    [ApiController]
    public class FormNotificationsApiController(IApplicationStatusService statusService, 
                                                IEmailGroupsAppService emailGroupsAppService, 
                                                ITemplateService templateService, 
                                                Notifications.IAutomatedNotificationAppService automatedNotificationAppService, 
                                                EmailAttachmentService emailAttachmentService, ICurrentUser currentUser,
                                                IEmailGroupUsersAppService emailGroupUsersAppService,
                                                IIdentityUserIntegrationService identityUserIntegrationService,
                                                IGrantApplicationAppService grantApplicationAppService, 
                                                ScheduledNotificationHelper scheduledNotificationHelper, 
                                                IApplicantEmailTemplateAppService applicantEmailTemplateService,
                                                EmailComposerAccessChecker emailAccessChecker) : ControllerBase
    {
        private static readonly List<PaymentStatusOptionDto> PaymentStatuses =
        [
            new() { Id = PaymentRequestStatus.Cancelled.ToString(), InternalStatus = "Canceled", OriginalSource = "Unity Payment Status" },
            new() { Id = CasPaymentRequestStatus.FullyPaid, InternalStatus = CasPaymentRequestStatus.FullyPaid, OriginalSource = "CAS Payment Status" },
            new() { Id = PaymentRequestStatus.HistoricalPayment.ToString(), InternalStatus = "Historical Payment", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L1Declined.ToString(), InternalStatus = "L1 Declined", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L1Pending.ToString(), InternalStatus = "L1 Pending", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L2Declined.ToString(), InternalStatus = "L2 Declined", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L2Pending.ToString(), InternalStatus = "L2 Pending", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L3Declined.ToString(), InternalStatus = "L3 Declined", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.L3Pending.ToString(), InternalStatus = "L3 Pending", OriginalSource = "Unity Payment Status" },
            new() { Id = CasPaymentRequestStatus.NotPaid, InternalStatus = CasPaymentRequestStatus.NotPaid, OriginalSource = "CAS Payment Status" },
            new() { Id = PaymentRequestStatus.Paid.ToString(), InternalStatus = "Paid", OriginalSource = "CAS Payment Status" },
            new() { Id = PaymentRequestStatus.FSB.ToString(), InternalStatus = "Sent to Accounts Payable", OriginalSource = "Unity Payment Status" },
            new() { Id = PaymentRequestStatus.Submitted.ToString(), InternalStatus = "Submitted to CAS", OriginalSource = "Unity Payment Status" }
        ];

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("payment-statuses")]
        public ActionResult<List<PaymentStatusOptionDto>> GetPaymentStatuses()
        {
            return Ok(PaymentStatuses);
        }
        // In-memory storage removed; persisting to ScheduledNotifications table via IAutomatedNotificationAppService


        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("templates")]
        public async Task<ActionResult<List<EmailTemplateDto>>> GetTemplates([FromQuery] string? templateType = null)
        {
            var templates = await templateService.GetTemplatesByTenant();
            if (!string.IsNullOrWhiteSpace(templateType))
            {
                templates = templates
                    .Where(t => string.Equals(t.TemplateType, templateType, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            var list = templates.Select(t => new EmailTemplateDto
            {
                Id = t.Id,
                Name = t.Name,
                Subject = t.Subject,
                Body = t.BodyHTML,
                SendFrom = t.SendFrom,
                RecipientCategory = t.RecipientCategory,
                RecipientIdentifier = t.RecipientIdentifier,
                TemplateType = t.TemplateType
            }).ToList();

            return Ok(list);
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("templates/{templateId:guid}/applicant-preview")]
        public async Task<ActionResult<ApplicantEmailTemplatePreviewDto>> GetApplicantTemplatePreview(Guid templateId, [FromQuery] Guid applicantId)
        {
            return Ok(await applicantEmailTemplateService.GetPreviewAsync(applicantId, templateId));
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("templates/{templateId:guid}/resolved-recipients")]
        public async Task<ActionResult<ResolvedRecipientsDto>> GetResolvedTemplateRecipients(Guid templateId, [FromQuery] Guid? applicationId = null)
        {
            // Check if the user has permission to create or edit emails for Applications
            if (applicationId.HasValue && applicationId.Value != Guid.Empty)
            {
                await emailAccessChecker.CheckOwnerAnyAsync(
                    applicationId.Value, Guid.Empty, EmailOperation.Create, EmailOperation.Edit);
            }

            var template = await templateService.GetTemplateById(templateId);
            if (template == null)
            {
                return NotFound();
            }

            var recipientCategory = template.RecipientCategory?.Trim();
            var recipientIdentifier = template.RecipientIdentifier?.Trim();
            if (string.IsNullOrWhiteSpace(recipientCategory) || string.IsNullOrWhiteSpace(recipientIdentifier))
            {
                return Ok(new ResolvedRecipientsDto { EmailTo = string.Empty });
            }

            if (string.Equals(recipientCategory, "Internal", StringComparison.OrdinalIgnoreCase))
            {
                var notification = new Notifications.ScheduledNotification
                {
                    RecipientCategory = recipientCategory,
                    RecipientIdentifier = recipientIdentifier
                };

                var emailTo = await scheduledNotificationHelper.GetInternalRecipientEmailAddressesAsync(
                    notification,
                    emailGroupsAppService,
                    emailGroupUsersAppService,
                    identityUserIntegrationService);

                return Ok(new ResolvedRecipientsDto { EmailTo = emailTo });
            }

            if (string.Equals(recipientCategory, "External", StringComparison.OrdinalIgnoreCase))
            {
                if (!applicationId.HasValue || applicationId.Value == Guid.Empty)
                {
                    return Ok(new ResolvedRecipientsDto { EmailTo = string.Empty });
                }

                var application = await grantApplicationAppService.GetAsync(applicationId.Value);
                var identifiers = recipientIdentifier
                    .Split(',')
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var emailAddresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var identifier in identifiers)
                {
                    if (identifier.Contains('@'))
                    {
                        emailAddresses.Add(identifier);
                        continue;
                    }

                    if (string.Equals(identifier, "ApplicationContact", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(application.ContactEmail))
                    {
                        emailAddresses.Add(application.ContactEmail);
                        continue;
                    }

                    if ((string.Equals(identifier, "Contact2", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(identifier, "SigningAuthority", StringComparison.OrdinalIgnoreCase)) &&
                        !string.IsNullOrWhiteSpace(application.Contact2Email))
                    {
                        emailAddresses.Add(application.Contact2Email);
                        continue;
                    }

                    if (string.Equals(identifier, "AdditionalContact", StringComparison.OrdinalIgnoreCase))
                    {
                        emailAddresses.UnionWith(await scheduledNotificationHelper.GetAdditionalContactEmailsAsync(applicationId.Value));
                    }
                }

                return Ok(new ResolvedRecipientsDto { EmailTo = string.Join("; ", emailAddresses) });
            }

            return Ok(new ResolvedRecipientsDto { EmailTo = string.Empty });
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpPost("email-template/{templateId}/copy-attachments")]
        public async Task<ActionResult<CopyAttachmentsResponseDto>> CopyTemplateAttachments(Guid templateId, [FromBody] CopyAttachmentsInput input)
        {
            if (input.EmailLogId == Guid.Empty)
                return BadRequest("EmailLogId is required");

            var email = await emailAccessChecker.CheckDraftEditAsync(input.EmailLogId);
            await emailAccessChecker.CheckTemplateAsync(templateId, email.ApplicantId);
            var copiedCount = await emailAttachmentService.ReplaceTemplateAttachmentsAsync(
                templateId,
                input.EmailLogId,
                currentUser.TenantId);

            return Ok(new CopyAttachmentsResponseDto { AttachmentCount = copiedCount });
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("email-template/{templateId}/validate-attachments")]
        public async Task<IActionResult> ValidateTemplateAttachments(Guid templateId)
        {
            await emailAttachmentService.ValidateTemplateAttachmentsAsync(templateId);
            return NoContent();
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpDelete("email-log/{emailLogId}/origin-attachments")]
        public async Task<ActionResult<CopyAttachmentsResponseDto>> DeleteOriginAttachments(Guid emailLogId)
        {
            await emailAccessChecker.CheckDraftEditAsync(emailLogId);
            var deletedCount = await emailAttachmentService.DeleteOriginAttachmentsAsync(emailLogId);
            return Ok(new CopyAttachmentsResponseDto { AttachmentCount = deletedCount });
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("statuses")]
        public async Task<ActionResult<List<object>>> GetApplicationStatuses()
        {
            var statuses = await statusService.GetListAsync();
            var list = statuses.Select(s => new { id = s.Id, internalStatus = s.InternalStatus }).ToList<object>();
            return Ok(list);
        }

        [Authorize(NotificationsPermissions.Email.Default)]
        [HttpGet("recipients")]
        public async Task<ActionResult<List<RecipientDto>>> GetRecipients([FromQuery] string category)
        {
            // For internal recipients, load EmailGroups from the notifications module and expose their Name
            if (string.Equals(category, "Internal", StringComparison.OrdinalIgnoreCase))
            {
                var groups = await emailGroupsAppService.GetListAsync();
                var list = groups.Select(g => new RecipientDto { Id = g.Name, DisplayName = g.Name }).ToList();
                return Ok(list);
            }

            // For external recipients we expose the contact choices required by the UI
            var externalContacts = new List<RecipientDto>
            {
                new() { Id = "ApplicationContact", DisplayName = "Contact #1" },
                new() { Id = "Contact2", DisplayName = "Contact #2" },
                new() { Id = "AdditionalContact", DisplayName = "Additional Contacts" }
            };

            if (string.Equals(category, "External", StringComparison.OrdinalIgnoreCase)) return Ok(externalContacts);

            return Ok(new List<RecipientDto>());
        }

        [HttpGet("{formId}")]
        [Authorize(NotificationsPermissions.Email.NotificationsTab)]
        public async Task<ActionResult<List<ScheduledNotificationDto>>> GetForForm(string formId)
        {
            if (!Guid.TryParse(formId, out var parsedFormId)) return BadRequest("Invalid form id");

            var listResult = await automatedNotificationAppService.GetListAsync(new Notifications.GetNotificationsInput { FormId = parsedFormId, MaxResultCount = 1000 });

            // Resolve template names and status labels
            var templateIds = listResult.Items.Select(x => x.EmailTemplateId).Where(id => id != Guid.Empty).Distinct().ToList();
            var templateMap = new Dictionary<Guid, EmailTemplate?>();
            foreach (var id in templateIds)
            {
                templateMap[id] = await templateService.GetTemplateById(id);
            }

            var statuses = await statusService.GetListAsync();
            var statusMap = statuses.ToDictionary(s => s.Id, s => s.InternalStatus);

            var items = listResult.Items.Select(e => new ScheduledNotificationDto
            {
                Id = e.Id,
                TemplateId = e.EmailTemplateId,
                TemplateName = templateMap.TryGetValue(e.EmailTemplateId, out var t) && t != null ? t.Name : "Template deleted",
                TemplateType = templateMap.TryGetValue(e.EmailTemplateId, out var template) && template != null
                    ? template.TemplateType
                    : TemplateTypes.Application,
                TriggerType = e.TriggerType,
                Module = e.Module ?? (e.TriggerType == "Event" ? "Application" : null),
                DateType = e.DateField,
                EventStatus = e.EventType ?? e.ApplicationStatus,
                EventStatusLabel = ResolveEventStatusLabel(e.EventType, e.ApplicationStatus),
                ApplicationStatusId = e.ApplicationStatusId,
                ApplicationStatusIds = ParseStatusIds(e.ApplicationStatusIds),
                RecipientCategory = e.RecipientCategory,
                RecipientIdentifier = e.RecipientIdentifier,
                CreatedAt = DateTime.UtcNow,
                IsActive = e.IsActive
            }).ToList();

            return Ok(items);
        }

        [Authorize(NotificationsPermissions.Email.ScheduleCreate)]
        [HttpPost("{formId}")]
        public async Task<ActionResult<ScheduledNotificationDto>> CreateForForm(string formId, [FromBody] CreateScheduledNotificationInput input)
        {
            if (input.TemplateId == Guid.Empty) return BadRequest("TemplateId required");

            if (!ValidateModule(input, out var moduleError)) return BadRequest(moduleError);

            if (string.Equals(input.TriggerType, "Event", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(input.RecipientIdentifier))
            {
                return BadRequest("RecipientIdentifier required for Event trigger");
            }

            if (string.Equals(input.TriggerType, "Event", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(input.Module, "Payment", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(input.EventStatus))
            {
                return BadRequest("EventStatus required for Event trigger");
            }

            if (string.Equals(input.TriggerType, "Event", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(input.Module, "Application", StringComparison.OrdinalIgnoreCase) &&
                !input.ApplicationStatusId.HasValue)
            {
                return BadRequest("ApplicationStatusId required for Application event trigger");
            }

            var template = await templateService.GetTemplateById(input.TemplateId);
            if (template == null) return BadRequest("Template not found");
            if (!string.Equals(template.TemplateType, TemplateTypes.Application, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Only Application templates can be used for application notifications.");
            }
            if (!Guid.TryParse(formId, out var parsedFormId)) return BadRequest("Invalid form id");

            // Resolve status label if an ApplicationStatusId was provided
            string? statusLabel = null;
            if (input.ApplicationStatusId.HasValue)
            {
                var statuses = await statusService.GetListAsync();
                var match = statuses.FirstOrDefault(s => s.Id == input.ApplicationStatusId.Value);
                if (match != null) statusLabel = match.InternalStatus;
            }

            var createDto = new Notifications.CreateUpdateNotificationDto
            {
                FormId = parsedFormId,
                EmailTemplateId = template.Id,
                TriggerType = input.TriggerType,
                Module = input.Module,
                TriggerDetail = input.TriggerType == "Date" ? input.DateType : input.Module == "Payment" ? ResolveEventStatusLabel(input.EventStatus, null) : statusLabel,
                IsActive = true,
                EventType = input.Module == "Payment" ? input.EventStatus : null,
                ApplicationStatusId = input.Module == "Application" ? input.ApplicationStatusId : null,
                ApplicationStatusIds = input.TriggerType == "Date" ? SerializeStatusIds(input.ApplicationStatusIds) : null,
                ApplicationStatus = statusLabel,
                DateField = input.DateType,
                RecipientCategory = input.RecipientCategory,
                RecipientIdentifier = input.RecipientIdentifier
            };

            var created = await automatedNotificationAppService.CreateAsync(createDto);

            var dto = new ScheduledNotificationDto
            {
                Id = created.Id,
                TemplateId = input.TemplateId,
                TemplateName = template.Name,
                TemplateType = template.TemplateType,
                TriggerType = created.TriggerType,
                Module = created.Module,
                DateType = created.DateField,
                EventStatus = created.EventType ?? created.ApplicationStatus,
                EventStatusLabel = ResolveEventStatusLabel(created.EventType, created.ApplicationStatus),
                ApplicationStatusId = created.ApplicationStatusId,
                ApplicationStatusIds = ParseStatusIds(created.ApplicationStatusIds),
                RecipientCategory = created.RecipientCategory,
                RecipientIdentifier = created.RecipientIdentifier,
                IsActive = created.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            return CreatedAtAction(nameof(GetForForm), new { formId }, dto);
        }

        [Authorize(NotificationsPermissions.Email.ScheduleDelete)]
        [HttpDelete("{formId}/{id:guid}")]
        public async Task<IActionResult> Delete(string formId, Guid id)
        {
            if (!Guid.TryParse(formId, out _))
            {
                return BadRequest("Invalid form id");
            }

            await automatedNotificationAppService.DeleteAsync(id);
            return NoContent();
        }

        [Authorize(NotificationsPermissions.Email.ScheduleCancel)]
        [HttpPatch("{formId}/{id:guid}/cancel")]
        public async Task<IActionResult> CancelNotification(string formId, Guid id)
        {
            if (!Guid.TryParse(formId, out _)) return BadRequest("Invalid form id");
            await automatedNotificationAppService.CancelAsync(id);
            return NoContent();
        }

        [Authorize(NotificationsPermissions.Email.Template.Default)]
        [HttpGet("can-delete-template/{templateId:guid}")]
        public async Task<ActionResult<object>> CanDeleteTemplate(Guid templateId)
        {
            var references = await automatedNotificationAppService.GetTemplateReferencesAsync(templateId);

            var associatedPlans = references
                .Where(n => n.IsActive)
                .Select(n =>
                    string.IsNullOrWhiteSpace(n.TriggerDetail)
                        ? $"{n.TriggerType} notification"
                        : $"{n.TriggerType} notification - {n.TriggerDetail}")
                .Distinct()
                .ToList();

            var inUse = associatedPlans.Count > 0;

            if (inUse)
            {
                return Ok(new
                {
                    canDelete = false,
                    errorMessage = "This template cannot be deleted because it is assigned to one or more active Scheduled Notifications. Please cancel these Scheduled Notifications or assign them a different template before deleting.",
                    notificationPlanNames = associatedPlans
                });
            }

            return Ok(new { canDelete = true, errorMessage = (string?)null, notificationPlanNames = Array.Empty<string>() });
        }

        [Authorize(NotificationsPermissions.Email.Template.Default)]
        [HttpGet("template-notification-plans/{templateId:guid}")]
        public async Task<ActionResult<object>> GetTemplateNotificationPlans(Guid templateId)
        {
            var references = await automatedNotificationAppService.GetTemplateReferencesAsync(templateId);
            var template = await templateService.GetTemplateById(templateId);

            var templateName = template?.Name ?? "Template deleted";
            var planNames = references
                .Where(n => n.IsActive)
                .Select(n => string.IsNullOrWhiteSpace(n.TriggerDetail)
                    ? $"{templateName} - {n.TriggerType} notification"
                    : $"{templateName} - {n.TriggerType} notification - {n.TriggerDetail}")
                .Distinct()
                .ToList();

            return Ok(new { notificationPlanNames = planNames });
        }

        [Authorize(NotificationsPermissions.Email.ScheduleCreate)]
        [HttpPut("{formId}/{id:guid}")]
        public async Task<ActionResult<ScheduledNotificationDto>> UpdateForForm(string formId, Guid id, [FromBody] CreateScheduledNotificationInput input)
        {
            if (!Guid.TryParse(formId, out var parsedFormId)) return BadRequest("Invalid form id");
            if (input.TemplateId == Guid.Empty) return BadRequest("TemplateId required");

            if (!ValidateModule(input, out var moduleError)) return BadRequest(moduleError);

            var template = await templateService.GetTemplateById(input.TemplateId);
            if (template == null) return BadRequest("Template not found");

            var existingNotification = await automatedNotificationAppService.GetAsync(id);
            var existingTemplate = await templateService.GetTemplateById(existingNotification.EmailTemplateId);
            if (existingTemplate != null &&
                !string.Equals(template.TemplateType, existingTemplate.TemplateType, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("The replacement template must have the same template type as the existing notification.");
            }
            if (!string.Equals(template.TemplateType, TemplateTypes.Application, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Only Application templates can be used for application notifications.");
            }

            string? statusLabel = null;
            if (input.ApplicationStatusId.HasValue)
            {
                var statuses = await statusService.GetListAsync();
                var match = statuses.FirstOrDefault(s => s.Id == input.ApplicationStatusId.Value);
                if (match != null) statusLabel = match.InternalStatus;
            }

            var updateDto = new Notifications.CreateUpdateNotificationDto
            {
                FormId = parsedFormId,
                EmailTemplateId = template.Id,
                TriggerType = input.TriggerType,
                Module = input.Module,
                TriggerDetail = input.TriggerType == "Date" ? input.DateType : input.Module == "Payment" ? ResolveEventStatusLabel(input.EventStatus, null) : statusLabel,
                IsActive = true,
                EventType = input.Module == "Payment" ? input.EventStatus : null,
                ApplicationStatusId = input.Module == "Application" ? input.ApplicationStatusId : null,
                ApplicationStatusIds = input.TriggerType == "Date" ? SerializeStatusIds(input.ApplicationStatusIds) : null,
                ApplicationStatus = statusLabel,
                DateField = input.DateType,
                RecipientCategory = input.RecipientCategory,
                RecipientIdentifier = input.RecipientIdentifier
            };

            var updated = await automatedNotificationAppService.UpdateAsync(id, updateDto);

            var dto = new ScheduledNotificationDto
            {
                Id = updated.Id,
                TemplateId = input.TemplateId,
                TemplateName = template.Name,
                TemplateType = template.TemplateType,
                TriggerType = updated.TriggerType,
                Module = updated.Module,
                DateType = updated.DateField,
                EventStatus = updated.EventType ?? updated.ApplicationStatus,
                EventStatusLabel = ResolveEventStatusLabel(updated.EventType, updated.ApplicationStatus),
                ApplicationStatusId = updated.ApplicationStatusId,
                ApplicationStatusIds = ParseStatusIds(updated.ApplicationStatusIds),
                RecipientCategory = updated.RecipientCategory,
                RecipientIdentifier = updated.RecipientIdentifier,
                IsActive = updated.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            return Ok(dto);
        }

        private static bool ValidateModule(CreateScheduledNotificationInput input, out string error)
        {
            error = string.Empty;
            if (!string.Equals(input.TriggerType, "Event", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(input.Module))
            {
                error = "Module required for Event trigger";
                return false;
            }

            if (!string.Equals(input.Module, "Application", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(input.Module, "Payment", StringComparison.OrdinalIgnoreCase))
            {
                error = "Module must be Application or Payment";
                return false;
            }

            return true;
        }

        // Payment event types are stored as status ids (e.g. "FSB"); map them to the label shown in the dropdown.
        private static string? ResolveEventStatusLabel(string? eventType, string? applicationStatus)
        {
            if (string.IsNullOrWhiteSpace(eventType))
            {
                return applicationStatus;
            }

            return PaymentStatuses.Find(s => string.Equals(s.Id, eventType, StringComparison.OrdinalIgnoreCase))?.InternalStatus
                ?? eventType;
        }

        private static string? SerializeStatusIds(IEnumerable<Guid> statusIds)
        {
            var values = statusIds?.Distinct().ToList() ?? new List<Guid>();
            return values.Count == 0 ? null : string.Join(',', values);
        }

        private static List<Guid> ParseStatusIds(string? statusIds)
        {
            return statusIds?
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(value => Guid.TryParse(value, out _))
                .Select(Guid.Parse)
                .Distinct()
                .ToList() ?? new List<Guid>();
        }
    }

    public record EmailTemplateDto
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Subject { get; init; } = string.Empty;
        public string Body { get; init; } = string.Empty;
        public string SendFrom { get; init; } = string.Empty;
        public string? RecipientCategory { get; init; }
        public string? RecipientIdentifier { get; init; }
        public string TemplateType { get; init; } = TemplateTypes.Application;
    }

    public record ScheduledNotificationDto
    {
        public Guid Id { get; init; }
        public Guid TemplateId { get; init; }
        public string TemplateName { get; init; } = string.Empty;
        public string TriggerType { get; init; } = string.Empty;
        public string? Module { get; init; }
        public string? DateType { get; init; }
        public string? EventStatus { get; init; }
        public string? EventStatusLabel { get; init; }
        public Guid? ApplicationStatusId { get; init; }
        public List<Guid> ApplicationStatusIds { get; init; } = new();
        public string? RecipientCategory { get; init; }
        public string? RecipientIdentifier { get; init; }
        public string TemplateType { get; init; } = TemplateTypes.Application;
        public DateTime CreatedAt { get; init; }
        public bool IsActive { get; init; }
    }

    public record PaymentStatusOptionDto
    {
        public string Id { get; init; } = string.Empty;
        public string InternalStatus { get; init; } = string.Empty;
        public string OriginalSource { get; init; } = string.Empty;
    }

    public record CreateScheduledNotificationInput
    {
        public Guid TemplateId { get; init; }
        public string TriggerType { get; init; } = "Date";
        public string? Module { get; init; }
        public string? DateType { get; init; }
        public Guid? ApplicationStatusId { get; init; }
        public List<Guid> ApplicationStatusIds { get; init; } = new();
        public string? EventStatus { get; init; }
        public string? RecipientCategory { get; init; }
        public string? RecipientIdentifier { get; init; }
    }

    public record RecipientDto
    {
        public string Id { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
    }

    public record CopyAttachmentsInput
    {
        public Guid EmailLogId { get; init; }
    }

    public record CopyAttachmentsResponseDto
    {
        public int AttachmentCount { get; init; }
    }

    public record ResolvedRecipientsDto
    {
        public string EmailTo { get; init; } = string.Empty;
    }
}
