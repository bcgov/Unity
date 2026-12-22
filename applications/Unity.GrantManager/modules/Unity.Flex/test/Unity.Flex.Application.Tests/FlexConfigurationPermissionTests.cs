using System;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Unity.Flex.Permissions;
using Unity.Flex.Scoresheets;
using Unity.Flex.WorksheetInstances;
using Unity.Flex.Worksheets;
using Xunit;

namespace Unity.Flex;

/// <summary>
/// The worksheet and scoresheet builders in Configuration Management are gated by the
/// "Worksheet" and "Scoresheet" permissions. The same app services also serve the application
/// details page and assessments (rendering and filling in worksheets and scoresheets), and those
/// users must not need the configuration permissions. These tests pin which methods are gated.
/// </summary>
public class FlexConfigurationPermissionTests
{
    [Theory]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.CreateAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.CreateSectionAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.EditAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.CloneAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.PublishAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.ArchiveAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.ResequenceSectionsAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.PasteAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.GetSnapshotAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.RestoreAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.ExportWorksheet))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.ImportWorksheetAsync))]
    [InlineData(typeof(WorksheetSectionAppService), nameof(WorksheetSectionAppService.EditAsync))]
    [InlineData(typeof(WorksheetSectionAppService), nameof(WorksheetSectionAppService.CreateCustomFieldAsync))]
    [InlineData(typeof(WorksheetSectionAppService), nameof(WorksheetSectionAppService.DeleteAsync))]
    [InlineData(typeof(WorksheetSectionAppService), nameof(WorksheetSectionAppService.ResequenceCustomFieldsAsync))]
    [InlineData(typeof(CustomFieldAppService), nameof(CustomFieldAppService.EditAsync))]
    [InlineData(typeof(CustomFieldAppService), nameof(CustomFieldAppService.DeleteAsync))]
    [InlineData(typeof(CustomFieldAppService), nameof(CustomFieldAppService.MoveToSectionAsync))]
    public void Should_Require_Worksheet_Permission_For_Worksheet_Configuration(Type service, string method)
    {
        GetPolicies(service, method).ShouldContain(FlexPermissions.Worksheets.Default);
    }

    [Fact]
    public void Should_Require_Delete_Permission_To_Delete_A_Worksheet()
    {
        GetPolicies(typeof(WorksheetAppService), nameof(WorksheetAppService.DeleteAsync))
            .ShouldContain(FlexPermissions.Worksheets.Delete);
    }

    [Theory]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.CreateAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.CreateQuestionInHighestOrderSectionAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.CreateSectionAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.UpdateAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.CloneScoresheetAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.DeleteAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.SaveOrder))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.ArchiveAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.PublishScoresheetAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.ExportScoresheet))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.ImportScoresheetAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.SaveScoresheetOrder))]
    [InlineData(typeof(QuestionAppService), nameof(QuestionAppService.UpdateAsync))]
    [InlineData(typeof(QuestionAppService), nameof(QuestionAppService.DeleteAsync))]
    [InlineData(typeof(SectionAppService), nameof(SectionAppService.UpdateAsync))]
    [InlineData(typeof(SectionAppService), nameof(SectionAppService.DeleteAsync))]
    public void Should_Require_Scoresheet_Permission_For_Scoresheet_Configuration(Type service, string method)
    {
        GetPolicies(service, method).ShouldContain(FlexPermissions.Scoresheets.Default);
    }

    // Used while viewing and filling in worksheets on the application details page.
    [Theory]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.GetAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.GetListByCorrelationAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.GetListByCorrelationAnchorAsync))]
    [InlineData(typeof(WorksheetAppService), nameof(WorksheetAppService.ExistsAsync))]
    [InlineData(typeof(CustomFieldAppService), nameof(CustomFieldAppService.GetAsync))]
    [InlineData(typeof(WorksheetInstanceAppService), nameof(WorksheetInstanceAppService.GetByCorrelationAnchorAsync))]
    [InlineData(typeof(WorksheetInstanceAppService), nameof(WorksheetInstanceAppService.CreateAsync))]
    [InlineData(typeof(WorksheetInstanceAppService), nameof(WorksheetInstanceAppService.UpdateAsync))]
    [InlineData(typeof(CustomFieldValueAppService), nameof(CustomFieldValueAppService.ExplicitSetAsync))]
    [InlineData(typeof(CustomFieldValueAppService), nameof(CustomFieldValueAppService.ExplicitAddAsync))]
    [InlineData(typeof(CustomFieldValueAppService), nameof(CustomFieldValueAppService.SyncWorksheetInstanceValueAsync))]
    [InlineData(typeof(WorksheetLinkAppService), nameof(WorksheetLinkAppService.GetListByCorrelationAsync))]
    // Used while scoring an assessment.
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.GetAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.GetNumericQuestionIdsAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.GetYesNoQuestionsAsync))]
    [InlineData(typeof(ScoresheetAppService), nameof(ScoresheetAppService.GetSelectListQuestionsAsync))]
    [InlineData(typeof(ScoresheetInstanceAppService), nameof(ScoresheetInstanceAppService.GetByCorrelationAsync))]
    [InlineData(typeof(ScoresheetInstanceAppService), nameof(ScoresheetInstanceAppService.ValidateAnswersAsync))]
    public void Should_Not_Require_Configuration_Permissions_For_Runtime_Use(Type service, string method)
    {
        var policies = GetPolicies(service, method);

        policies.ShouldNotContain(FlexPermissions.Worksheets.Default);
        policies.ShouldNotContain(FlexPermissions.Worksheets.Delete);
        policies.ShouldNotContain(FlexPermissions.Scoresheets.Default);
    }

    private static string?[] GetPolicies(Type service, string method)
    {
        var methodInfo = service.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == method && m.DeclaringType == service)
            .ShouldHaveSingleItem();

        return [.. methodInfo.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Concat(service.GetCustomAttributes<AuthorizeAttribute>(inherit: true))
            .Select(attribute => attribute.Policy)];
    }
}
