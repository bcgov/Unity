using System.Threading.Tasks;
using Unity.Modules.Shared;
using Volo.Abp.SettingManagement;
using Volo.Abp.SettingManagement.Web.Pages.SettingManagement;

namespace Unity.GrantManager.Web.Settings;

public class ApplicationUiSettingPageContributor : SettingPageContributorBase
{
    public override Task ConfigureAsync(SettingPageCreationContext context)
    {
        RequiredFeatures(SettingManagementFeatures.Enable);
        RequiredPermissions(UnitySelector.TenantManagement.Default);
        return Task.CompletedTask;
    }
}
