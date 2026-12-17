using Microsoft.AspNetCore.Identity;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Identity;
using Unity.GrantManager.Permissions;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Users;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

/// <summary>
/// Decides which tenant a backfill run targets and whether the signed-in user may run it there.
///
/// A person has a separate user account (and separate role/permission grants) in every tenant they
/// belong to, linked by their login subject. So the Application Forms permission is checked as the
/// person's own account in the target tenant, never as the account they happen to be signed in with:
/// holding the permission in one tenant gives nothing in another.
/// </summary>
public class ProjectInfoWorksheetBackfillTenantAuthorizer(
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    ITenantRepository tenantRepository,
    IUserAccountsRepository userAccountsRepository,
    IDataFilter dataFilter,
    IUserClaimsPrincipalFactory<IdentityUser> claimsPrincipalFactory,
    IPermissionChecker permissionChecker) : ITransientDependency
{
    // Same claim UserTenantAppService uses to list the tenants a person can switch to.
    private const string SubjectClaim = "preferred_username";

    /// <summary>
    /// Returns the target tenant's id: <paramref name="tenantId"/>, else <paramref name="tenantName"/>,
    /// else the current tenant. Throws when there is none, or when the user has no account holding the
    /// Application Forms permission in it. An unknown tenant gets the same answer as a forbidden one,
    /// so the endpoint can't be used to discover tenant names.
    /// </summary>
    public virtual async Task<Guid> ResolveAuthorizedTenantIdAsync(Guid? tenantId, string? tenantName)
    {
        var targetTenantId = await FindTargetTenantIdAsync(tenantId, tenantName);

        var subject = currentUser.FindClaim(SubjectClaim)?.Value;
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw AccessDenied();
        }

        IdentityUser? account;
        using (dataFilter.Disable<IMultiTenant>())
        {
            account = (await userAccountsRepository.GetListByOidcSub(subject.ToSubjectWithoutIdp()))
                .FirstOrDefault(a => a.TenantId == targetTenantId);
        }

        if (account == null || !account.IsActive)
        {
            throw AccessDenied();
        }

        using (currentTenant.Change(targetTenantId))
        {
            var principal = await claimsPrincipalFactory.CreateAsync(account);
            if (!await permissionChecker.IsGrantedAsync(principal, GrantManagerPermissions.ApplicationForms.Default))
            {
                throw AccessDenied();
            }
        }

        return targetTenantId;
    }

    private async Task<Guid> FindTargetTenantIdAsync(Guid? tenantId, string? tenantName)
    {
        var hasId = tenantId.HasValue && tenantId.Value != Guid.Empty;
        if (!hasId && string.IsNullOrWhiteSpace(tenantName))
        {
            return currentTenant.Id
                ?? throw new BusinessException(GrantManagerDomainErrorCodes.ProjectInfoBackfillTenantRequired);
        }

        Tenant? tenant;
        // Tenants live in the host database.
        using (currentTenant.Change(null))
        {
            tenant = hasId
                ? await tenantRepository.FindAsync(tenantId!.Value, includeDetails: false)
                : await tenantRepository.FindByNameAsync(tenantName!.Trim().ToUpperInvariant(), includeDetails: false);
        }

        return tenant?.Id ?? throw AccessDenied();
    }

    private static AbpAuthorizationException AccessDenied() =>
        new(code: GrantManagerDomainErrorCodes.ProjectInfoBackfillTenantAccessDenied);
}
