using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.UI.Widgets;
using Volo.Abp.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Unity.GrantManager.GrantApplications;
using Unity.Modules.Shared;

namespace Unity.GrantManager.Web.Views.Shared.Components.ApplicationContactsWidget
{
    [Widget(
        RefreshUrl = "Widgets/ApplicationContacts/RefreshApplicationContacts",
        ScriptTypes = new[] { typeof(ApplicationContactsWidgetScriptBundleContributor) },
        StyleTypes = new[] { typeof(ApplicationContactsWidgetStyleBundleContributor) },
        AutoInitialize = false,
        RequiredPolicies = new [] { UnitySelector.ApplicantManagement.Contacts.Default })]
    public class ApplicationContactsWidgetViewComponent : AbpViewComponent
    {
        private readonly IApplicationContactService _applicationContactService;

        public ApplicationContactsWidgetViewComponent(IApplicationContactService applicationContactService)
        {
            _applicationContactService = applicationContactService;
        }

        public async Task<IViewComponentResult> InvokeAsync(Guid applicationId)
        {
            var allContacts = await _applicationContactService.GetListByApplicationAsync(applicationId);
            // Contact Information and Signing Authority are edited in their own sections
            List<ApplicationContactDto> applicationContacts = allContacts
                .Where(c => c.ContactType == ApplicationContactOptionList.AdditionalContact
                         || c.ContactType == ApplicationContactOptionList.AdditionalContact2)
                .ToList();
            ApplicationContactsWidgetViewModel model = new() {
                ApplicationContacts = applicationContacts,
                ApplicationId = applicationId
            };

            return View(model);
        }
    }

    public class ApplicationContactsWidgetStyleBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files
              .AddIfNotContains("/Views/Shared/Components/ApplicationContactsWidget/Default.css");
        }
    }

    public class ApplicationContactsWidgetScriptBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files
              .AddIfNotContains("/Views/Shared/Components/ApplicationContactsWidget/Default.js");
            context.Files
              .AddIfNotContains("/Pages/ApplicationContact/EditContactModal.js");
        }
    }
}
