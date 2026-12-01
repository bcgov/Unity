using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Notifications;
using Unity.Notifications.EmailGroups;
using Unity.Notifications.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Identity.Integration;

namespace Unity.GrantManager.Events
{
    /// <summary>
    /// Helper service for scheduled notification processing - shared logic between
    /// date-based (DateBasedScheduledNotificationJob) notifications.
    /// </summary>
    public partial class ScheduledNotificationHelper(
        ILoggerFactory loggerFactory,
        IRepository<ApplicationContact, Guid> applicationContactRepository)
    {
        private readonly ILogger<ScheduledNotificationHelper> _logger = loggerFactory.CreateLogger<ScheduledNotificationHelper>();

        /// <summary>
        /// Generated regex for template token replacement - compiled at compile-time.
        /// Matches {{token}} patterns where token is one or more word characters.
        /// </summary>
        [GeneratedRegex(@"\{\{(\w+)\}\}")]
        private static partial Regex TokenRegex();
        /// <summary>
        /// Builds the token-to-value dictionary from the application and applicant agent,
        /// matching the MapTo paths defined in the TemplateVariable seed data.
        /// </summary>
        public static Dictionary<string, string> BuildTokenValues(
            Application application,
            ApplicationContact? contactInfo,
            string templateType = "Application",
            ApplicationContact? contact2Info = null)
        {
            if (string.Equals(templateType, "Applicant", StringComparison.OrdinalIgnoreCase))
            {
                Applicant? applicantForApplicantTemplate = null;
                try { applicantForApplicantTemplate = application.Applicant; } catch { /* navigation property may not be loaded */ }
                return BuildApplicantTokenValues(applicantForApplicantTemplate);
            }

            Applicant? applicant = null;
            try { applicant = application.Applicant; } catch { /* navigation property may not be loaded */ }

            ApplicationStatus? applicationStatus = null;
            try { applicationStatus = application.ApplicationStatus; } catch { /* navigation property may not be loaded */ }

            ApplicationForm? applicationForm = null;
            try { applicationForm = application.ApplicationForm; } catch { /* navigation property may not be loaded */ }

            var declineRationale = application.DeclineRational ?? string.Empty;
            if (AssessmentResultsOptionsList.DeclineRationalActionList.TryGetValue(declineRationale, out var declineRationaleDisplayValue))
            {
                declineRationale = declineRationaleDisplayValue;
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["applicant_name"]              = applicant?.ApplicantName ?? string.Empty,
                ["applicant_id"]                = applicant?.UnityApplicantId ?? string.Empty,
                ["organization_name"]           = applicant?.OrgName ?? applicant?.NonRegisteredBusinessName ?? string.Empty,
                ["submission_number"]           = application.ReferenceNo,
                ["submission_date"]             = application.SubmissionDate.ToString("yyyy-MM-dd"),
                ["status"]                      = applicationStatus?.InternalStatus.ToString() ?? string.Empty,
                ["approved_amount"]             = application.ApprovedAmount.ToString("$#,##0.00"),
                ["requested_amount"]            = application.RequestedAmount.ToString("$#,##0.00"),
                ["recommended_amount"]          = application.RecommendedAmount.ToString("$#,##0.00"),
                ["approval_date"]               = application.FinalDecisionDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                ["decline_rationale"]           = declineRationale,
                ["community"]                   = application.Community ?? string.Empty,
                ["project_name"]                = application.ProjectName,
                ["project_summary"]             = application.ProjectSummary ?? string.Empty,
                ["project_start_date"]          = application.ProjectStartDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                ["project_end_date"]            = application.ProjectEndDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                ["fiscal_year_end"]             = applicant?.FiscalYearEnd?.ToString("yyyy-MM-dd") ?? string.Empty,
                ["contact_name"]                = contactInfo?.ContactName ?? string.Empty,
                ["contact_full_name"]           = contactInfo?.ContactName ?? string.Empty,
                ["contact_title"]               = contactInfo?.ContactTitle ?? string.Empty,
                ["contact2_name"]               = contact2Info?.ContactName ?? string.Empty,
                ["contact2_full_name"]          = contact2Info?.ContactName ?? string.Empty,
                ["contact2_title"]              = contact2Info?.ContactTitle ?? string.Empty,
                ["category"]                    = applicationForm?.Category ?? string.Empty,
                ["today_date"]                  = DateTime.Today.ToString("MMMM d, yyyy"),
                ["unity_application_id"]        = application.UnityApplicationId ?? string.Empty
            };
        }

        public static Dictionary<string, string> BuildApplicantTokenValues(Applicant? applicant)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["applicant_name"]    = applicant?.ApplicantName ?? string.Empty,
                ["organization_name"] = applicant?.OrgName ?? string.Empty,
                ["applicant_id"]      = applicant?.UnityApplicantId ?? string.Empty,
                ["today_date"]        = DateTime.Today.ToString("MMMM d, yyyy")
            };
        }

        /// <summary>
        /// Replaces all {{token}} occurrences in the template text with their resolved values.
        /// Unknown tokens are left as-is.
        /// </summary>
        public static string RenderTemplate(string template, Dictionary<string, string> tokenValues)
        {
            if (string.IsNullOrEmpty(template)) return template;

            return TokenRegex().Replace(template, match =>
            {
                var token = match.Groups[1].Value;
                return tokenValues.TryGetValue(token, out var value) ? value : match.Value;
            });
        }


        /// <summary>
        /// Internal category: RecipientIdentifier is a comma-separated list of email group names.
        /// Resolve the groups, their users, and their identity email addresses.
        /// </summary>
        public async Task PublishToEmailGroupAsync(
            IEmailGroupsAppService emailGroupsAppService,
            IEmailGroupUsersAppService emailGroupUsersAppService,
            IIdentityUserIntegrationService identityUserIntegrationService,
            ILocalEventBus localEventBus,
            ScheduledNotification notification,
            EmailNotificationEvent emailEvent)
        {
            var recipientEmails = await GetInternalRecipientEmailAddressesAsync(
                notification,
                emailGroupsAppService,
                emailGroupUsersAppService,
                identityUserIntegrationService);

            var recipients = recipientEmails
                .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (recipients.Count == 0)
            {
                _logger.LogWarning(
                    "ScheduledNotificationHelper: No resolvable email addresses in any groups for notification {NotificationId}, skipping.",
                    notification.Id);
                return;
            }

            emailEvent.EmailAddressList = [.. recipients];
            await localEventBus.PublishAsync(emailEvent);
        }

        /// <summary>
        /// External category: RecipientIdentifier is a comma-separated list of "ApplicationContact",
        /// "Contact2" and/or "AdditionalContact".
        /// Resolve the emails from the application record for each recipient type.
        /// </summary>
        public async Task PublishToExternalRecipientAsync(
            ILocalEventBus localEventBus,
            ScheduledNotification notification,
            Application application,
            ApplicationContact? contactInfo,
            EmailNotificationEvent emailEvent)
        {
            // Split comma-separated recipient identifiers and collect unique email addresses
            var recipientIdentifiers = notification.RecipientIdentifier?
                .Split(',')
                .Select(r => r.Trim())
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .ToList() ?? [];

            if (recipientIdentifiers.Count == 0)
            {
                _logger.LogWarning(
                    "ScheduledNotificationHelper: No recipient identifiers provided for notification {NotificationId}, skipping.",
                    notification.Id);
                return;
            }

            var emailAddresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var recipientId in recipientIdentifiers)
            {
                string? emailTo = null;

                if (string.Equals(recipientId, "AdditionalContact", StringComparison.OrdinalIgnoreCase))
                {
                    var additionalEmails = await GetAdditionalContactEmailsAsync(application.Id);
                    if (additionalEmails.Count == 0)
                    {
                        _logger.LogWarning(
                            "ScheduledNotificationHelper: No email address found for '{Identifier}' on application {ApplicationId}, skipping identifier.",
                            recipientId, application.Id);
                    }

                    emailAddresses.UnionWith(additionalEmails);
                    continue;
                }

                if (string.Equals(recipientId, "ApplicationContact", StringComparison.OrdinalIgnoreCase))
                {
                    emailTo = contactInfo?.ContactEmail;
                }
                else if (string.Equals(recipientId, "Contact2", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(recipientId, "SigningAuthority", StringComparison.OrdinalIgnoreCase))
                {
                    emailTo = await GetApplicationContactEmailAsync(application.Id, ApplicationContactOptionList.Contact2);
                }
                else
                {
                    _logger.LogWarning(
                        "ScheduledNotificationHelper: Unknown external RecipientIdentifier '{Identifier}' for notification {NotificationId}, skipping identifier.",
                        recipientId, notification.Id);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(emailTo))
                {
                    _logger.LogWarning(
                        "ScheduledNotificationHelper: No email address found for '{Identifier}' on application {ApplicationId}, skipping identifier.",
                        recipientId, application.Id);
                    continue;
                }

                emailAddresses.Add(emailTo);
            }

            if (emailAddresses.Count == 0)
            {
                _logger.LogWarning(
                    "ScheduledNotificationHelper: No resolvable email addresses for any recipients on application {ApplicationId}, skipping notification {NotificationId}.",
                    application.Id, notification.Id);
                return;
            }

            emailEvent.EmailAddressList = [.. emailAddresses];
            await localEventBus.PublishAsync(emailEvent);
        }

        /// <summary>
        /// Returns the email addresses of the application's Additional Contact(s): contacts of type
        /// "Additional Contact" and "Additional Contact2".
        /// </summary>
        public async Task<List<string>> GetAdditionalContactEmailsAsync(Guid applicationId)
        {
            var contacts = await applicationContactRepository.GetListAsync(c =>
                c.ApplicationId == applicationId
                && (c.ContactType == ApplicationContactOptionList.AdditionalContact
                    || c.ContactType == ApplicationContactOptionList.AdditionalContact2));

            return contacts
                .Select(c => c.ContactEmail?.Trim())
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private async Task<string?> GetApplicationContactEmailAsync(Guid applicationId, string contactType)
        {
            var contact = await applicationContactRepository.FirstOrDefaultAsync(c =>
                c.ApplicationId == applicationId && c.ContactType == contactType);
            return contact?.ContactEmail;
        }

        /// <summary>
        /// Resolves internal recipient email addresses by looking up email groups and their member email addresses.
        /// Used for draft creation and other contexts where only a string list of emails is needed.
        /// </summary>
        public async Task<string> GetInternalRecipientEmailAddressesAsync(
            ScheduledNotification notification,
            IEmailGroupsAppService emailGroupsAppService,
            IEmailGroupUsersAppService emailGroupUsersAppService,
            IIdentityUserIntegrationService identityUserIntegrationService)
        {
            try
            {
                var emailAddresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allGroups = await emailGroupsAppService.GetListAsync();

                // Split comma-separated recipient identifiers and process each
                var recipientIdentifiers = notification.RecipientIdentifier?
                    .Split(',')
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .ToList() ?? [];

                foreach (var recipientId in recipientIdentifiers)
                {
                    var group = allGroups.FirstOrDefault(g =>
                        string.Equals(g.Name, recipientId, StringComparison.OrdinalIgnoreCase));

                    if (group == null)
                    {
                        _logger.LogWarning(
                            "ScheduledNotificationHelper: Email group '{GroupName}' not found for notification {NotificationId}.",
                            recipientId, notification.Id);
                        continue;
                    }

                    var groupUsers = await emailGroupUsersAppService.GetEmailGroupUsersByGroupIdAsync(group.Id);
                    if (groupUsers.Count == 0)
                    {
                        _logger.LogWarning(
                            "ScheduledNotificationHelper: Email group '{GroupName}' has no members for notification {NotificationId}.",
                            recipientId, notification.Id);
                        continue;
                    }

                    foreach (var groupUser in groupUsers)
                    {
                        try
                        {
                            var userInfo = await identityUserIntegrationService.FindByIdAsync(groupUser.UserId);
                            if (userInfo?.Email != null)
                            {
                                emailAddresses.Add(userInfo.Email);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "ScheduledNotificationHelper: Error retrieving email for user {UserId} in group '{GroupName}'.",
                                groupUser.UserId, recipientId);
                        }
                    }
                }

                return string.Join("; ", emailAddresses);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "ScheduledNotificationHelper: Error getting internal recipient email addresses for notification {NotificationId}.",
                    notification.Id);
                return string.Empty;
            }
        }           
    }
}
