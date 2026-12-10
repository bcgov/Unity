using Microsoft.Extensions.Logging;
using Quartz;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Notifications;
using Unity.GrantManager.Settings;
using static Unity.GrantManager.Notifications.NotificationDateFields;
using Unity.Modules.Shared.Utils;
using Unity.Notifications.EmailGroups;
using Unity.Notifications.Emails;
using Unity.Notifications.Events;
using Unity.Notifications.Settings;
using Unity.Notifications.Templates;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Features;
using Volo.Abp.Identity.Integration;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.TenantManagement;

namespace Unity.GrantManager.Events
{
    /// <summary>
    /// Quartz background job that runs nightly to process date-based scheduled notifications.
    /// Checks if application trigger dates (DueDate, NotificationDate, ProjectStartDate, ProjectEndDate,
    /// ContractExecutionDate, FiscalYearEnd) have passed and sends emails accordingly.
    /// </summary>
    [DisallowConcurrentExecution]
    public class DateBasedScheduledNotificationJob : UnityQuartzBackgroundWorkerBase, ITransientDependency
    {
        protected override bool UsesTenantAuditScopes => true;

        private readonly IRepository<ScheduledNotification, Guid> _scheduledNotificationRepository;
        private readonly IApplicationRepository _applicationRepository;
        private readonly IRepository<ScheduledNotificationTracking, Guid> _trackingRepository;
        private readonly IRepository<ApplicationContact, Guid> _applicationContactRepository;
        private readonly ITenantRepository _tenantRepository;
        private readonly ILocalEventBus _localEventBus;
        private readonly ITemplatesRepository _templatesRepository;
        private readonly IEmailGroupsAppService _emailGroupsAppService;
        private readonly IEmailGroupUsersAppService _emailGroupUsersAppService;
        private readonly IIdentityUserIntegrationService _identityUserIntegrationService;
        private readonly IFeatureChecker _featureChecker;
        private readonly ISettingProvider _settingProvider;
        private readonly ICurrentTenant _currentTenant;
        private readonly ScheduledNotificationHelper _scheduledNotificationHelper;
        private readonly ILogger<DateBasedScheduledNotificationJob> _logger;

        public DateBasedScheduledNotificationJob(
            IRepository<ScheduledNotification, Guid> scheduledNotificationRepository,
            IApplicationRepository applicationRepository,
            IRepository<ScheduledNotificationTracking, Guid> trackingRepository,
            IRepository<ApplicationContact, Guid> applicationContactRepository,
            ITenantRepository tenantRepository,
            ILocalEventBus localEventBus,
            ITemplatesRepository templatesRepository,
            IEmailGroupsAppService emailGroupsAppService,
            IEmailGroupUsersAppService emailGroupUsersAppService,
            IIdentityUserIntegrationService identityUserIntegrationService,
            IFeatureChecker featureChecker,
            ISettingProvider settingProvider,
            ICurrentTenant currentTenant,
            ScheduledNotificationHelper scheduledNotificationHelper,
            SettingManager settingManager,
            ILogger<DateBasedScheduledNotificationJob> logger)
        {
            _scheduledNotificationRepository = scheduledNotificationRepository;
            _applicationRepository = applicationRepository;
            _trackingRepository = trackingRepository;
            _applicationContactRepository = applicationContactRepository;
            _tenantRepository = tenantRepository;
            _localEventBus = localEventBus;
            _templatesRepository = templatesRepository;
            _emailGroupsAppService = emailGroupsAppService;
            _emailGroupUsersAppService = emailGroupUsersAppService;
            _identityUserIntegrationService = identityUserIntegrationService;
            _featureChecker = featureChecker;
            _settingProvider = settingProvider;
            _currentTenant = currentTenant;
            _scheduledNotificationHelper = scheduledNotificationHelper;
            _logger = logger;

            const string defaultCronExpression = "0 0 10 1/1 * ? *";
            string cronExpression = defaultCronExpression;

            try
            {
                var settingsValue = SettingDefinitions
                    .GetSettingsValue(settingManager,
                        SettingsConstants.BackgroundJobs.DateBasedNotificationSchedule_Expression);

                if (!settingsValue.IsNullOrEmpty())
                {
                    if (CronExpression.IsValidExpression(settingsValue))
                    {
                        cronExpression = settingsValue;
                    }
                    else
                    {
                        _logger.LogWarning("Invalid cron expression '{CronExpression}' for date-based notifications, reverting to default '{DefaultCronExpression}'",
                            settingsValue, defaultCronExpression);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading cron setting for date-based notifications, reverting to default '{CronExpression}'", defaultCronExpression);
            }

            if (!cronExpression.IsNullOrEmpty())
            {
                JobDetail = JobBuilder
                    .Create<DateBasedScheduledNotificationJob>()
                    .WithIdentity(nameof(DateBasedScheduledNotificationJob))
                    .Build();

                Trigger = TriggerBuilder
                    .Create()
                    .WithIdentity(nameof(DateBasedScheduledNotificationJob))
                    .WithSchedule(CronScheduleBuilder.CronSchedule(cronExpression)
                        .WithMisfireHandlingInstructionIgnoreMisfires())
                    .Build();
                }
        }

        protected override async Task ExecuteInBackgroundAsync(IJobExecutionContext context)
        {
            try
            {
                _logger.LogInformation("DateBasedScheduledNotificationJob: Starting execution.");

                // Get all active tenants
                var allTenants = await _tenantRepository.GetListAsync();

                if (allTenants.Count == 0)
                {
                    _logger.LogInformation("DateBasedScheduledNotificationJob: No tenants found.");
                    return;
                }

                _logger.LogInformation("DateBasedScheduledNotificationJob: Processing notifications for {TenantCount} tenant(s).", allTenants.Count);

                // Process each tenant separately
                foreach (var tenant in allTenants)
                {
                    await ExecuteInTenantAuditScopeAsync(tenant.Id, async () =>
                    {
                        _logger.LogDebug("DateBasedScheduledNotificationJob: Processing notifications for tenant '{TenantName}' ({TenantId}).", tenant.Name, tenant.Id);
                        await ProcessTenantNotificationsAsync();
                    });
                }

                _logger.LogInformation("DateBasedScheduledNotificationJob: Completed execution.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DateBasedScheduledNotificationJob: Error during execution.");
            }
        }

        private async Task ProcessTenantNotificationsAsync()
        {
            try
            {
                // Check if Notifications feature is enabled for this tenant
                if (!await _featureChecker.IsEnabledAsync("Unity.Notifications"))
                {
                    _logger.LogInformation("DateBasedScheduledNotificationJob: Notifications feature is not enabled for current tenant, skipping.");
                    return;
                }

                // Get all active date-based notifications for this tenant (now in correct tenant context)
                var notifications = (await _scheduledNotificationRepository.GetListAsync(
                    n => n.IsActive
                      && n.TriggerType == "Date"
                      && !string.IsNullOrEmpty(n.DateField)))
                    .ToList();

                if (notifications.Count == 0)
                {
                    _logger.LogDebug("DateBasedScheduledNotificationJob: No active date-based notifications found for current tenant.");
                    return;
                }

                _logger.LogInformation("DateBasedScheduledNotificationJob: Processing {Count} date-based notifications for current tenant.", notifications.Count);

                // Extract unique FormIds from date-based notifications only.
                var formIds = notifications
                    .Select(n => n.FormId)
                    .Distinct()
                    .ToList();

                if (formIds.Count == 0)
                {
                    _logger.LogDebug("DateBasedScheduledNotificationJob: No forms with date-based notifications found for current tenant.");
                    return;
                }

                var today = DateTime.UtcNow.Date;

                // OPTIMIZATION: Single query to get all applications for all forms with past dates
                // Only queries applications where FormId exists in ScheduledNotifications with Date trigger type
                // Only eager-loads Applicant (needed for FiscalYearEnd matching), not the full details graph
                var allApplications = await _applicationRepository.GetListForDateBasedNotificationsAsync(formIds, today);

                if (allApplications.Count == 0)
                {
                    _logger.LogDebug("DateBasedScheduledNotificationJob: No applications with past dates found across all forms.");
                    return;
                }

                // OPTIMIZATION: Batch query all tracking records for all notifications
                var notificationIds = notifications.Select(n => n.Id).ToList();
                var allTracking = (await _trackingRepository.GetListAsync(
                    t => notificationIds.Contains(t.ScheduledNotificationId)))
                    .ToList();

                // OPTIMIZATION: Batch load all needed templates upfront instead of querying per notification (N+1 problem)
                var uniqueTemplateIds = notifications.Select(n => n.EmailTemplateId).Distinct().ToHashSet();
                var templatesDict = (await _templatesRepository.GetByTenentIdAsync(_currentTenant.Id))
                    .Where(t => uniqueTemplateIds.Contains(t.Id))
                    .ToDictionary(t => t.Id);

                // Batch load contacts to avoid a per-application query.
                var applicationIds = allApplications.Select(a => a.Id).ToList();
                var contactsByApplication = (await _applicationContactRepository.GetListAsync(
                        c => applicationIds.Contains(c.ApplicationId)
                             && (c.ContactType == ApplicationContactOptionList.ContactInformation
                                 || c.ContactType == ApplicationContactOptionList.Contact2)))
                    .GroupBy(c => (c.ApplicationId, c.ContactType))
                    .ToDictionary(group => group.Key, group => group.First());

                var defaultFromAddress = await _settingProvider.GetOrNullAsync(NotificationsSettings.Mailing.DefaultFromAddress);
                string emailFrom = defaultFromAddress ?? "NoReply@gov.bc.ca";

                // Group by notification and process
                foreach (var notification in notifications)
                {
                    // Get template from pre-loaded dictionary instead of querying per notification
                    if (!templatesDict.TryGetValue(notification.EmailTemplateId, out var template))
                    {
                        _logger.LogWarning(
                            "DateBasedScheduledNotificationJob: Email template {TemplateId} not found for notification {NotificationId}, skipping.",
                            notification.EmailTemplateId, notification.Id);
                        continue;
                    }

                    // Get applications for this form
                    var applicationsForForm = allApplications
                        .Where(a => a.ApplicationFormId == notification.FormId)
                        .Where(a => MatchesDateField(a, notification.DateField, today))
                        .Where(a => MatchesStatusFilter(a, notification.ApplicationStatusIds))
                        .ToList();

                    if (applicationsForForm.Count == 0)
                    {
                        _logger.LogDebug(
                            "DateBasedScheduledNotificationJob: No applications with past dates found for form {FormId}, skipping notification {NotificationId}.",
                            notification.FormId, notification.Id);
                        continue;
                    }

                    // Get already-notified app IDs for this specific notification
                    var notifiedAppIds = allTracking
                        .Where(t => t.ScheduledNotificationId == notification.Id
                                 && t.DateField == notification.DateField)
                        .Where(t => applicationsForForm.Any(application =>
                            application.Id == t.ApplicationId
                            && GetDateFieldValue(application, notification.DateField)?.Date == t.TriggerDate?.Date))
                        .Select(t => t.ApplicationId)
                        .ToHashSet();

                    // Filter out already-notified applications
                    var applicationsToProcess = applicationsForForm
                        .Where(a => !notifiedAppIds.Contains(a.Id))
                        .ToList();

                    if (applicationsToProcess.Count == 0)
                    {
                        _logger.LogDebug(
                            "DateBasedScheduledNotificationJob: All applications have already been notified for notification {NotificationId}, skipping.",
                            notification.Id);
                        continue;
                    }

                    _logger.LogInformation(
                        "DateBasedScheduledNotificationJob: Processing {Count} applications with past dates for notification {NotificationId}.",
                        applicationsToProcess.Count, notification.Id);

                    foreach (var application in applicationsToProcess)
                    {
                        await ProcessApplicationForNotificationAsync(
                            notification, application, template, emailFrom, contactsByApplication);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DateBasedScheduledNotificationJob: Error processing notifications for current tenant.");
            }
        }

        internal static bool MatchesStatusFilter(Application application, string? applicationStatusIds)
        {
            if (string.IsNullOrWhiteSpace(applicationStatusIds))
            {
                return true;
            }

            var statusIds = applicationStatusIds
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(value => Guid.TryParse(value, out _))
                .Select(Guid.Parse)
                .ToHashSet();

            return statusIds.Count == 0 || statusIds.Contains(application.ApplicationStatusId);
        }

        internal static bool MatchesDateField(Application application, string? dateField, DateTime today)
        {
            var triggerDate = GetDateFieldValue(application, dateField);
            return triggerDate.HasValue && triggerDate.Value.Date <= today.Date;
        }

        // Applicant is a required relationship (non-nullable ApplicantId), so it is never legitimately null;
        // the getter only throws InvalidOperationException when the navigation was not eager-loaded.
        private static DateOnly? GetApplicantFiscalYearEnd(Application application)
        {
            Applicant? applicant;
            try
            {
                applicant = application.Applicant;
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            return applicant?.FiscalYearEnd;
        }

        /// <summary>
        /// Claims the (application, notification, date field, trigger date) slot by persisting the tracking
        /// record first, then publishes the email. The claim is committed per application so that one failing
        /// record can no longer roll back tracking for the whole tenant, which previously caused every
        /// matching application to be re-emailed on every run.
        /// </summary>
        private async Task ProcessApplicationForNotificationAsync(
            ScheduledNotification notification,
            Application application,
            EmailTemplate template,
            string emailFrom,
            Dictionary<(Guid, string), ApplicationContact> contactsByApplication)
        {
            var isInternal = string.Equals(notification.RecipientCategory, "Internal", StringComparison.OrdinalIgnoreCase);
            var isExternal = string.Equals(notification.RecipientCategory, "External", StringComparison.OrdinalIgnoreCase);
            if (!isInternal && !isExternal)
            {
                _logger.LogWarning(
                    "DateBasedScheduledNotificationJob: Unknown recipient category '{Category}' for notification {NotificationId}, skipping.",
                    notification.RecipientCategory, notification.Id);
                return;
            }

            var tracking = CreateTrackingRecord(notification, application);
            if (tracking == null)
            {
                return;
            }

            try
            {
                await _trackingRepository.InsertAsync(tracking, autoSave: true);
            }
            catch (Exception ex)
            {
                // Without a persisted tracking record the next run would send again, so do not send at all.
                _logger.LogError(ex,
                    "DateBasedScheduledNotificationJob: Could not record tracking for application {ApplicationId} and notification {NotificationId}; email not sent to avoid duplicates.",
                    application.Id, notification.Id);
                return;
            }

            try
            {
                contactsByApplication.TryGetValue((application.Id, ApplicationContactOptionList.ContactInformation), out var contactInfo);
                contactsByApplication.TryGetValue((application.Id, ApplicationContactOptionList.Contact2), out var contact2Info);
                var tokenValues = ScheduledNotificationHelper.BuildTokenValues(application, contactInfo, template.TemplateType, contact2Info);
                string subject = ScheduledNotificationHelper.RenderTemplate(template.Subject, tokenValues);
                string body = ScheduledNotificationHelper.RenderTemplate(
                    string.IsNullOrWhiteSpace(template.BodyHTML) ? template.BodyText : template.BodyHTML,
                    tokenValues);


                // Build email event with common properties
                var emailEvent = new EmailNotificationEvent
                {
                    TenantId = _currentTenant.Id,
                    ApplicationId = application.Id,
                    ScheduledNotificationId = notification.Id,
                    TemplateId = template.Id,
                    EmailTemplateName = template.Name,
                    Subject = subject,
                    Body = body,
                    EmailFrom = emailFrom,
                    Action = EmailAction.SendDateDriven, // Default action, may be overridden in helper methods
                    RetryAttempts = 0
                };

                if (isInternal)
                {
                    await _scheduledNotificationHelper.PublishToEmailGroupAsync(
                        _emailGroupsAppService, _emailGroupUsersAppService, _identityUserIntegrationService,
                        _localEventBus, notification, emailEvent);
                }
                else
                {
                    await _scheduledNotificationHelper.PublishToExternalRecipientAsync(
                        _localEventBus, notification, application, contactInfo, emailEvent);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "DateBasedScheduledNotificationJob: Error processing application {ApplicationId} for notification {NotificationId}; releasing tracking so it is retried next run.",
                    application.Id, notification.Id);
                await ReleaseTrackingAsync(tracking);
            }
        }

        private async Task ReleaseTrackingAsync(ScheduledNotificationTracking tracking)
        {
            try
            {
                await _trackingRepository.DeleteAsync(tracking.Id, autoSave: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "DateBasedScheduledNotificationJob: Could not release tracking {TrackingId}; application {ApplicationId} will not be retried.",
                    tracking.Id, tracking.ApplicationId);
            }
        }

        private ScheduledNotificationTracking? CreateTrackingRecord(
            ScheduledNotification notification,
            Application application)
        {
            if (!string.Equals(notification.TriggerType, "Date", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(notification.DateField))
            {
                _logger.LogWarning(
                    "DateBasedScheduledNotificationJob: Notification {NotificationId} is not a valid date-based notification, cannot create tracking record.",
                    notification.Id);
                return null;
            }

            var triggerDate = GetDateFieldValue(application, notification.DateField);
            if (triggerDate == null)
            {
                _logger.LogWarning(
                    "DateBasedScheduledNotificationJob: No {DateField} value for application {ApplicationId}, cannot track notification {NotificationId}; skipping.",
                    notification.DateField, application.Id, notification.Id);
                return null;
            }

            var tracking = new ScheduledNotificationTracking(
                Guid.NewGuid(),
                application.Id,
                notification.Id,
                notification.DateField,
                triggerDate.Value,
                DateTime.UtcNow);

            _logger.LogInformation(
                "DateBasedScheduledNotificationJob: Notification {NotificationId} ready to be tracked for application {ApplicationId}.",
                notification.Id, application.Id);

            return tracking;
        }

        /// <summary>
        /// Resolves the trigger date for the configured date field. Used both for matching and for the
        /// tracking record / duplicate check, so every supported field must be handled here; a field that
        /// resolves to null here can never be tracked and would otherwise be re-sent on every run.
        /// </summary>
        internal static DateTime? GetDateFieldValue(Application application, string? dateField)
        {
            return dateField switch
            {
                NotificationDate => application.NotificationDate,
                DueDate => application.DueDate,
                ProjectStartDate => application.ProjectStartDate,
                ProjectEndDate => application.ProjectEndDate,
                ContractExecutionDate => application.ContractExecutionDate,
                // The notification will not send if the FYE Date has no value
                FiscalYearEnd => GetApplicantFiscalYearEnd(application) is { } fiscalYearEnd
                    ? fiscalYearEnd.ToDateTime(TimeOnly.MinValue)
                    : null,
                _ => null
            };
        }
    }
}
