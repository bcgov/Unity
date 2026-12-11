using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using Unity.GrantManager.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Unity.GrantManager.Identity;

public class SettingManagementAccessCheckerTests
{
    private const string TagsPermission = "SettingManagement.Tags";
    private const string TagsDeletePermission = "SettingManagement.Tags.Delete";
    private const string DisabledPermission = "SettingManagement.Emailing";
    private const string OtherGroupPermission = "GrantApplicationManagement.Applications";

    private readonly IPermissionDefinitionManager _definitions = Substitute.For<IPermissionDefinitionManager>();
    private readonly IPermissionChecker _permissionChecker = Substitute.For<IPermissionChecker>();
    private readonly HashSet<string> _granted = [];
    private string[] _checkedNames = [];

    public SettingManagementAccessCheckerTests()
    {
        // Current-user overload.
        _permissionChecker
            .IsGrantedAsync(Arg.Any<string[]>())
            .Returns(call => Evaluate(call.ArgAt<string[]>(0), hasUser: true));

        // Explicit-principal overload: like ABP, a null principal has no grants.
        _permissionChecker
            .IsGrantedAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string[]>())
            .Returns(call => Evaluate(call.ArgAt<string[]>(1), hasUser: call.ArgAt<ClaimsPrincipal?>(0) != null));
    }

    private MultiplePermissionGrantResult Evaluate(string[] names, bool hasUser)
    {
        _checkedNames = names;
        var result = new MultiplePermissionGrantResult(names);
        foreach (var name in names.Where(name => hasUser && _granted.Contains(name)))
        {
            result.Result[name] = PermissionGrantResult.Granted;
        }
        return result;
    }

    private void DefineGroups(bool includeSettingManagement = true)
    {
        var context = new PermissionDefinitionContext(Substitute.For<IServiceProvider>());

        if (includeSettingManagement)
        {
            var settingManagement = context.AddGroup(SettingManagementPermissions.GroupName);
            settingManagement.AddPermission(TagsPermission).AddChild(TagsDeletePermission);
            settingManagement.AddPermission(DisabledPermission).IsEnabled = false;
        }

        context.AddGroup("GrantApplicationManagement").AddPermission(OtherGroupPermission);

        _definitions.GetGroupsAsync().Returns(context.Groups.Values.ToList());
    }

    private SettingManagementAccessChecker CreateChecker() => new(_definitions, _permissionChecker);

    [Fact]
    public async Task Should_Grant_When_Any_Setting_Management_Permission_Is_Granted()
    {
        DefineGroups();
        _granted.Add(TagsPermission);

        (await CreateChecker().IsGrantedAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_Check_The_Current_User_When_No_Principal_Is_Given()
    {
        DefineGroups();
        _granted.Add(TagsPermission);

        (await CreateChecker().IsGrantedAsync()).ShouldBeTrue();
        await _permissionChecker.Received(1).IsGrantedAsync(Arg.Any<string[]>());
        await _permissionChecker.DidNotReceive().IsGrantedAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string[]>());
    }

    [Fact]
    public async Task Should_Check_The_Given_Principal()
    {
        DefineGroups();
        _granted.Add(TagsPermission);
        var principal = new ClaimsPrincipal(new ClaimsIdentity("Test"));

        (await CreateChecker().IsGrantedAsync(principal)).ShouldBeTrue();
        await _permissionChecker.Received(1).IsGrantedAsync(principal, Arg.Any<string[]>());
    }

    [Fact]
    public async Task Should_Grant_When_Only_A_Child_Permission_Is_Granted()
    {
        DefineGroups();
        _granted.Add(TagsDeletePermission);

        (await CreateChecker().IsGrantedAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_Deny_When_Only_Permissions_Outside_The_Group_Are_Granted()
    {
        DefineGroups();
        _granted.Add(OtherGroupPermission);

        (await CreateChecker().IsGrantedAsync()).ShouldBeFalse();
        _checkedNames.ShouldNotContain(OtherGroupPermission);
    }

    [Fact]
    public async Task Should_Ignore_Disabled_Permissions()
    {
        DefineGroups();
        _granted.Add(DisabledPermission);

        (await CreateChecker().IsGrantedAsync()).ShouldBeFalse();
        _checkedNames.ShouldBe([TagsPermission, TagsDeletePermission], ignoreOrder: true);
    }

    [Fact]
    public async Task Should_Deny_When_Setting_Management_Group_Is_Not_Defined()
    {
        DefineGroups(includeSettingManagement: false);

        (await CreateChecker().IsGrantedAsync()).ShouldBeFalse();
        await _permissionChecker.DidNotReceive().IsGrantedAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string[]>());
        await _permissionChecker.DidNotReceive().IsGrantedAsync(Arg.Any<string[]>());
    }
}
