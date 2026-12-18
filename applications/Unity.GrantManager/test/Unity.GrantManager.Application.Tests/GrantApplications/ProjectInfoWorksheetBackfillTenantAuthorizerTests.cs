using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using NSubstitute;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;
using Unity.GrantManager.Identity;
using Unity.GrantManager.Permissions;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Users;
using Xunit;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Unity.GrantManager.GrantApplications;

/// <summary>
/// The backfill is an ordinary signed-in ABP auto API that takes a tenant id or name. These tests pin
/// that a user can only run it for a tenant where their own account holds the Application Forms permission.
/// </summary>
public class ProjectInfoWorksheetBackfillTenantAuthorizerTests
{
    private const string Subject = "abc123@idir";

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly ICurrentTenant _currentTenant = Substitute.For<ICurrentTenant>();
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly IUserAccountsRepository _userAccountsRepository = Substitute.For<IUserAccountsRepository>();
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _principalFactory = Substitute.For<IUserClaimsPrincipalFactory<IdentityUser>>();
    private readonly IPermissionChecker _permissionChecker = Substitute.For<IPermissionChecker>();
    private readonly List<IdentityUser> _accounts = [];
    private readonly ProjectInfoWorksheetBackfillTenantAuthorizer _authorizer;

    public ProjectInfoWorksheetBackfillTenantAuthorizerTests()
    {
        _currentUser.FindClaim("preferred_username").Returns(new Claim("preferred_username", Subject));
        _userAccountsRepository.GetListByOidcSub("ABC123").Returns(_accounts);
        _principalFactory.CreateAsync(Arg.Any<IdentityUser>())
            .Returns(ci => new ClaimsPrincipal(new ClaimsIdentity([new Claim("uid", ci.Arg<IdentityUser>().Id.ToString())])));

        _authorizer = new ProjectInfoWorksheetBackfillTenantAuthorizer(_currentUser, _currentTenant, _tenantRepository,
            _userAccountsRepository, Substitute.For<IDataFilter>(), _principalFactory, _permissionChecker);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Should_RequireSignIn_When_CallingBackfill()
    {
        var method = typeof(ProjectInfoWorksheetBackfillAppService).GetMethod(nameof(ProjectInfoWorksheetBackfillAppService.RunAsync))!;

        typeof(ProjectInfoWorksheetBackfillAppService).GetCustomAttribute<AuthorizeAttribute>().ShouldNotBeNull();
        method.GetCustomAttribute<AuthorizeAttribute>().ShouldNotBeNull();
        method.GetCustomAttribute<AllowAnonymousAttribute>().ShouldBeNull();
        (typeof(IProjectInfoWorksheetBackfillAppService).GetCustomAttribute<RemoteServiceAttribute>()?.IsEnabled ?? true).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_ReturnTenant_When_UserHasPermissionThereById()
    {
        var tenant = GivenTenant("Forestry");
        var account = GivenAccount(tenant.Id, granted: true);

        var result = await _authorizer.ResolveAuthorizedTenantIdAsync(tenant.Id, "Some Other Tenant");

        result.ShouldBe(tenant.Id);
        await _permissionChecker.Received(1).IsGrantedAsync(
            Arg.Is<ClaimsPrincipal>(p => p.FindFirst("uid")!.Value == account.Id.ToString()),
            GrantManagerPermissions.ApplicationForms.Default);
        await _tenantRepository.DidNotReceiveWithAnyArgs().FindByNameAsync(default!, default);
    }

    [Fact]
    public async Task Should_ReturnTenant_When_FoundByTrimmedName()
    {
        var tenant = GivenTenant("Forestry Tenant");
        GivenAccount(tenant.Id, granted: true);

        var result = await _authorizer.ResolveAuthorizedTenantIdAsync(null, " Forestry Tenant ");

        result.ShouldBe(tenant.Id);
    }

    [Fact]
    public async Task Should_UseCurrentTenant_When_NoTenantGiven()
    {
        var currentTenantId = Guid.NewGuid();
        _currentTenant.Id.Returns(currentTenantId);
        GivenAccount(currentTenantId, granted: true);

        var result = await _authorizer.ResolveAuthorizedTenantIdAsync(null, null);

        result.ShouldBe(currentTenantId);
    }

    [Fact]
    public async Task Should_ThrowTenantRequired_When_NoTenantGivenOnHost()
    {
        _currentTenant.Id.Returns((Guid?)null);

        var ex = await Should.ThrowAsync<BusinessException>(() => _authorizer.ResolveAuthorizedTenantIdAsync(null, " "));

        ex.Code.ShouldBe(GrantManagerDomainErrorCodes.ProjectInfoBackfillTenantRequired);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Should_Deny_When_UserHasNoAccountInTargetTenant()
    {
        var tenant = GivenTenant("Other");
        GivenAccount(Guid.NewGuid(), granted: true);

        await ShouldBeDenied(tenant.Id);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Should_Deny_When_AccountLacksPermissionInTargetTenant()
    {
        var tenant = GivenTenant("Other");
        GivenAccount(tenant.Id, granted: false);

        await ShouldBeDenied(tenant.Id);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Should_Deny_When_AccountIsInactive()
    {
        var tenant = GivenTenant("Other");
        GivenAccount(tenant.Id, granted: true).SetIsActive(false);

        await ShouldBeDenied(tenant.Id);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Should_DenyLikeForbidden_When_TenantUnknown()
    {
        _tenantRepository.FindAsync(Arg.Any<Guid>(), Arg.Any<bool>()).Returns((Tenant?)null);

        await ShouldBeDenied(Guid.NewGuid());
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Should_Deny_When_SubjectClaimMissing()
    {
        var tenant = GivenTenant("Forestry");
        GivenAccount(tenant.Id, granted: true);
        _currentUser.FindClaim("preferred_username").Returns((Claim?)null);

        await ShouldBeDenied(tenant.Id);
    }

    private async Task ShouldBeDenied(Guid tenantId)
    {
        var ex = await Should.ThrowAsync<AbpAuthorizationException>(() => _authorizer.ResolveAuthorizedTenantIdAsync(tenantId, null));
        ex.Code.ShouldBe(GrantManagerDomainErrorCodes.ProjectInfoBackfillTenantAccessDenied);
    }

    private Tenant GivenTenant(string name)
    {
        // Tenant's constructor is protected internal; build one through reflection for the test.
        var tenant = (Tenant)Activator.CreateInstance(typeof(Tenant), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            null, [Guid.NewGuid(), name, name.ToUpperInvariant()], null)!;
        _tenantRepository.FindAsync(tenant.Id, Arg.Any<bool>()).Returns(tenant);
        _tenantRepository.FindByNameAsync(name.ToUpperInvariant(), Arg.Any<bool>()).Returns(tenant);
        return tenant;
    }

    private IdentityUser GivenAccount(Guid tenantId, bool granted)
    {
        var account = new IdentityUser(Guid.NewGuid(), "user-" + tenantId.ToString("N")[..6], "user@example.com", tenantId);
        _accounts.Add(account);
        _permissionChecker
            .IsGrantedAsync(Arg.Is<ClaimsPrincipal>(p => p.FindFirst("uid")!.Value == account.Id.ToString()), GrantManagerPermissions.ApplicationForms.Default)
            .Returns(granted);
        return account;
    }
}
