using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Unity.GrantManager.Permissions;
using Volo.Abp.DependencyInjection;

namespace Unity.GrantManager.Web.Identity.Authorization;

public class AnySettingManagementPermissionRequirement : IAuthorizationRequirement
{
}

public class AnySettingManagementPermissionAuthorizationHandler(
    SettingManagementAccessChecker settingManagementAccessChecker)
    : AuthorizationHandler<AnySettingManagementPermissionRequirement>, ITransientDependency
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AnySettingManagementPermissionRequirement requirement)
    {
        if (await settingManagementAccessChecker.IsGrantedAsync(context.User))
        {
            context.Succeed(requirement);
        }
    }
}
