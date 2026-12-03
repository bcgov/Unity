using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Unity.AI.Permissions;
using Unity.Flex.Permissions;
using Unity.GrantManager.ApplicantPortal;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Permissions;
using Unity.Modules.Shared;
using Unity.Notifications.Permissions;
using Unity.Payments.PaymentConfigurations;
using Unity.Payments.Permissions;

using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;

namespace Unity.GrantManager.Web.Pages.ConfigurationManagement;

[Authorize(SettingManagementAccessChecker.PolicyName)]
public class IndexModel(
    IPaymentConfigurationAppService paymentConfigurationAppService,
    IApplicationStatusService applicationStatusService,
    IApplicantPortalMessageAppService applicantPortalMessageService,
    IConfiguration configuration,
    IFeatureChecker featureChecker,
    IPermissionChecker permissionChecker) : GrantManagerPageModel
{
    public Guid? AccountCodingId { get; set; }
    public string? PaymentIdPrefix { get; set; }
    public string MaxFileSize { get; set; } = string.Empty;
    public MultipleIdentitiesMessageDto MultipleIdentitiesMessage { get; set; } = new();
    public IList<ApplicantPortalStatusDto> Statuses { get; set; } = [];

    // Visibility flags
    public bool ShowNotifications { get; set; }
    public bool ShowApplicantPortal { get; set; }
    public bool ShowPayments { get; set; }
    public bool ShowPaymentAccountCoding { get; set; }
    public bool ShowPaymentSettings { get; set; }
    public bool ShowCustomFields { get; set; }
    public bool ShowScoresheets { get; set; }
    public bool ShowTags { get; set; }
    public bool ShowAI { get; set; }
    public bool ShowProgramDetails { get; set; }

    public async Task OnGetAsync()
    {
        MaxFileSize = configuration["S3:MaxFileSize"] ?? "";

        // Resolve feature + permission flags
        ShowNotifications = await featureChecker.IsEnabledAsync("Unity.Notifications")
            && await permissionChecker.IsGrantedAsync(NotificationsPermissions.Settings);

        bool isPaymentsFeatureEnabled = await featureChecker.IsEnabledAsync("Unity.Payments");
        bool isAuthorizedForPaymentConfiguration = await permissionChecker.IsGrantedAsync(UnitySettingManagementPermissions.ConfigurePayments);
        ShowPayments = isPaymentsFeatureEnabled && isAuthorizedForPaymentConfiguration;

        ShowPaymentAccountCoding = ShowPayments
            && await permissionChecker.IsGrantedAsync(PaymentsPermissions.Payments.Default);
        ShowPaymentSettings = ShowPayments
            && await permissionChecker.IsGrantedAsync(UnitySelector.Payment.Summary.Default);

        bool isFlexEnabled = await featureChecker.IsEnabledAsync("Unity.Flex");
        ShowCustomFields = isFlexEnabled
            && await permissionChecker.IsGrantedAsync(FlexPermissions.Worksheets.Default);
        ShowScoresheets = isFlexEnabled
            && await permissionChecker.IsGrantedAsync(FlexPermissions.Scoresheets.Default);

        ShowTags = await permissionChecker.IsGrantedAsync(UnitySelector.SettingManagement.Tags.Default);

        // ConfigureAI is only enabled when at least one AI feature is on (see AIPermissionDefinitionProvider)
        ShowAI = await permissionChecker.IsGrantedAsync(AIPermissions.Configuration.ConfigureAI);

        ShowProgramDetails = await permissionChecker.IsGrantedAsync(UnitySettingManagementPermissions.EditProgramDetails);

        // Applicant portal statuses and messages are tenant data
        ShowApplicantPortal = CurrentTenant.Id != null
            && await permissionChecker.IsGrantedAsync(UnitySettingManagementPermissions.ApplicantPortal);

        if (ShowApplicantPortal)
        {
            MultipleIdentitiesMessage = await applicantPortalMessageService.GetMultipleIdentitiesAsync();
            Statuses = await applicationStatusService.GetApplicantPortalStatusListAsync();
        }

        // Load payment data only if visible
        if (ShowPayments)
        {
            var paymentConfiguration = await paymentConfigurationAppService.GetAsync();
            if (paymentConfiguration != null)
            {
                AccountCodingId = paymentConfiguration.DefaultAccountCodingId;
                PaymentIdPrefix = paymentConfiguration.PaymentIdPrefix;
            }
        }
    }
}
