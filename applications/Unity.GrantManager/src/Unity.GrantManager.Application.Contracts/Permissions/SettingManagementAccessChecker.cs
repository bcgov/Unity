using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.SettingManagement;

namespace Unity.GrantManager.Permissions;

/// <summary>
/// Decides who can reach Configuration Management: anyone granted at least one permission in
/// the "Setting Management" permission group. The group is read from the permission definitions
/// at runtime, so permissions that other modules (Flex, AI, Notifications, ...) add to the group
/// are picked up without changing this class. Disabled permissions and permissions whose feature
/// is off are never reported as granted by IPermissionChecker, so they do not open access.
/// </summary>
public class SettingManagementAccessChecker(
    IPermissionDefinitionManager permissionDefinitionManager,
    IPermissionChecker permissionChecker) : ITransientDependency
{
    public const string PolicyName = "AnySettingManagementPermission";

    /// <summary>Checks the current user.</summary>
    public virtual Task<bool> IsGrantedAsync()
    {
        // Must use the principal-less overload: it resolves the current user. Passing a null
        // principal to IsGrantedAsync(ClaimsPrincipal?, string[]) checks no user at all.
        return IsAnyGrantedAsync(permissionChecker.IsGrantedAsync);
    }

    /// <summary>Checks the given principal (e.g. AuthorizationHandlerContext.User).</summary>
    public virtual Task<bool> IsGrantedAsync(ClaimsPrincipal principal)
    {
        return IsAnyGrantedAsync(names => permissionChecker.IsGrantedAsync(principal, names));
    }

    private async Task<bool> IsAnyGrantedAsync(Func<string[], Task<MultiplePermissionGrantResult>> check)
    {
        var permissionNames = await GetPermissionNamesAsync();
        if (permissionNames.Length == 0)
        {
            return false;
        }

        var result = await check(permissionNames);
        return result.Result.Values.Any(grant => grant == PermissionGrantResult.Granted);
    }

    protected virtual async Task<string[]> GetPermissionNamesAsync()
    {
        var groups = await permissionDefinitionManager.GetGroupsAsync();
        var settingManagementGroup = groups.FirstOrDefault(group => group.Name == SettingManagementPermissions.GroupName);
        if (settingManagementGroup == null)
        {
            return [];
        }

        return [.. settingManagementGroup
            .GetPermissionsWithChildren()
            .Where(permission => permission.IsEnabled)
            .Select(permission => permission.Name)];
    }
}
