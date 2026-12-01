using Shouldly;
using Unity.Modules.Shared;
using Xunit;

namespace Unity.GrantManager.Flex;

public class CustomFieldPermissionsTests
{
    [Fact]
    public void Should_RequireSolitaryTabPermission_ForCustomTab()
    {
        CustomFieldPermissions.GetUpdatePermission(FlexConsts.CustomTab)
            .ShouldBe(UnitySelector.Custom.SolitaryTab.Update);
    }

    [Theory]
    [InlineData(FlexConsts.ApplicantInfoUiAnchor)]
    [InlineData(FlexConsts.ProjectInfoUiAnchor)]
    [InlineData(FlexConsts.AssessmentInfoUiAnchor)]
    [InlineData(FlexConsts.FundingAgreementInfoUiAnchor)]
    [InlineData(FlexConsts.PaymentInfoUiAnchor)]
    public void Should_RequireExistingTabPermission_ForBuiltInTabs(string uiAnchor)
    {
        CustomFieldPermissions.GetUpdatePermission(uiAnchor)
            .ShouldBe(UnitySelector.Custom.ExistingTab.Update);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(FlexConsts.Preview)]
    [InlineData("UnknownAnchor")]
    public void Should_RequireExistingTabPermission_ForOtherAnchors(string? uiAnchor)
    {
        // Anything that is not a solitary custom tab must still need an edit permission,
        // so a crafted anchor cannot skip the check.
        CustomFieldPermissions.GetUpdatePermission(uiAnchor)
            .ShouldBe(UnitySelector.Custom.ExistingTab.Update);
    }
}
