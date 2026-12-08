using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.UI.Widgets;
using Volo.Abp.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Unity.GrantManager.Applications;
using Unity.GrantManager.ApplicantProfile;
using Unity.GrantManager.GrantApplications;
using Unity.Notifications.Emails;
using Volo.Abp.Settings;
using Unity.Notifications.Settings;
using Unity.Notifications.Features;
using Volo.Abp.Features;
using System.Threading.Tasks;
using Unity.Notifications.Templates;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Linq;
using Volo.Abp.Domain.Repositories;

namespace Unity.GrantManager.Web.Views.Shared.Components.EmailsWidget
{
    [Widget(
        RefreshUrl = "Widgets/Emails/RefreshEmails",
        ScriptTypes = [typeof( EmailsWidgetScriptBundleContributor)],
        StyleTypes = [typeof( EmailsWidgetStyleBundleContributor)],
        AutoInitialize = true)]
    public class EmailsWidgetViewComponent(ISettingProvider settingProvider, IApplicationRepository applicationRepository, IRepository<ApplicationContact, Guid> applicationContactRepository, ITemplateService templateService, IApplicantContactQueryService contactQueryService, EmailComposerAccessChecker emailAccessChecker, IFeatureChecker featureChecker) : AbpViewComponent
    {
       
        public async Task<IViewComponentResult> InvokeAsync(Guid applicationId, Guid currentUserId, bool noDraftPreviewMode = false, Guid applicantId = default)
        {
            string emailTo;
            // System emails (e.g. FSB payment batches) have no application or applicant: there is nothing to
            // look up or compose against, so the widget only displays the selected email, read-only.
            var isOwnerlessEmail = applicationId == Guid.Empty && applicantId == Guid.Empty && !noDraftPreviewMode;
            if (isOwnerlessEmail)
            {
                emailTo = string.Empty;
            }
            else if (applicantId != Guid.Empty)
            {
                await emailAccessChecker.CheckOwnerAsync(applicationId, applicantId, EmailOperation.View);
                var contacts = await contactQueryService.GetByApplicantIdAsync(applicantId);
                emailTo = contacts.Contacts.Where(c => c.IsPrimary).OrderByDescending(c => c.CreationTime).FirstOrDefault()?.Email ?? string.Empty;
            }
            else
            {
                var application = await applicationRepository.WithBasicDetailsAsync(applicationId);
                var applicationContacts = await applicationContactRepository.GetListAsync(c =>
                    c.ApplicationId == applicationId
                    && (c.ContactType == ApplicationContactOptionList.ContactInformation
                        || c.ContactType == ApplicationContactOptionList.Contact2));
                var contactInfo = applicationContacts.FirstOrDefault(c =>
                    c.ContactType == ApplicationContactOptionList.ContactInformation);
                var contact2 = applicationContacts.FirstOrDefault(c =>
                    c.ContactType == ApplicationContactOptionList.Contact2);
                emailTo = string.Join("; ", new[]
                {
                    contactInfo?.ContactEmail ?? application?.ApplicantAgent?.Email,
                    contact2?.ContactEmail
                }
                    .Where(email => !string.IsNullOrWhiteSpace(email))
                    .Select(email => email!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase));
            }

            var defaultFromAddress = await settingProvider.GetOrNullAsync(NotificationsSettings.Mailing.DefaultFromAddress);
            var enableEmailDelay = await featureChecker.IsEnabledAsync(NotificationsFeatureConsts.IndividualScheduledNotification)
                && string.Equals(
                    await settingProvider.GetOrNullAsync(NotificationsSettings.Mailing.EnableEmailDelay),
                    "true", StringComparison.OrdinalIgnoreCase);

            EmailsWidgetViewModel model = new()
            {
                ApplicationId = applicationId,
                ApplicantId = applicantId,
                CurrentUserId = currentUserId,
                EmailTo = emailTo,
                EmailFrom = defaultFromAddress ?? "NoReply@gov.bc.ca",
                EnableEmailDelay = enableEmailDelay,
                NoDraftPreviewMode = noDraftPreviewMode,
                Capabilities = isOwnerlessEmail
                    ? new EmailCapabilitiesDto { CanView = true }
                    : await emailAccessChecker.GetCapabilitiesAsync(EmailOwnerTypes.FromIds(applicantId))
            };
            await PopulateTemplates(model);

            return View(model);
        }
        private async Task PopulateTemplates(EmailsWidgetViewModel model)
        {
            var templates = (await templateService.GetTemplatesByTenant())
                .Where(t => string.Equals(t.TemplateType, model.TemplateType, StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            templates.ForEach(t =>
           {
               model.TemplatesList.Add(new SelectListItem() { Value = t.Id.ToString(), Text = t.Name });

           });
        }
                   
    }

    public class  EmailsWidgetStyleBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files.AddIfNotContains("/Views/Shared/Components/EmailsWidget/Default.css");
            context.Files.AddIfNotContains("/libs/select2/dist/css/select2.min.css");
        }
    }

    public class  EmailsWidgetScriptBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files.AddIfNotContains("/Views/Shared/Components/EmailsWidget/Default.js");
            context.Files.AddIfNotContains("/libs/pubsub-js/src/pubsub.js");
            context.Files.AddIfNotContains("/libs/select2/dist/js/select2.full.min.js");
        }
    }
}
