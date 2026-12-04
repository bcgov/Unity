using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;

namespace Unity.GrantManager.Identity;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityUserAppService), typeof(IdentityUserAppService))]
public class UnityIdentityUserAppService : IdentityUserAppService
{
    public UnityIdentityUserAppService(
        IdentityUserManager userManager,
        IIdentityUserRepository userRepository,
        IIdentityRoleRepository roleRepository,
        IOptions<IdentityOptions> identityOptions,
        IPermissionChecker permissionChecker) 
        : base(userManager, userRepository, roleRepository, identityOptions, permissionChecker)
    {
    }

    /// <summary>
    /// Determines whether the current user has an administrator role.
    /// </summary>
    /// <returns>A task whose result is true if the current user has an administrator role; otherwise, false.</returns>
    /// <remarks>
    /// This was included to override the default implementation of HasAdminRoleAsync in IdentityUserAppService, 
    /// which only checks for the "admin" role. This implementation prevents privilage escalation for non-admin roles.
    /// - https://abp.io/support/questions/10630/UpdateRolesAsync-changes-in-IdentityUserAppService-caused-bug#answer-3a20ee84-e089-dd6d-8e39-f8bab4670398
    /// - https://github.com/abpframework/abp/pull/24775
    /// </remarks>
    protected override Task<bool> HasAdminRoleAsync()
    {
        var roles = CurrentUser.FindClaims(AbpClaimTypes.Role).ToList();
        return Task.FromResult(
            roles.Any(c => UnityRoles.AdminRoles.Contains(c.Value))
        );
    }
}
