using Shouldly;
using Unity.Flex.Worksheets;
using Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;
using Xunit;

namespace Unity.GrantManager.GrantApplications;

/// <summary>
/// Mapping rules for backfilling the retired core Project Info fields into the "projectinfo-v1"
/// worksheet. Definitions below are copied from worksheet_Project Info_projectinfo-v1.json.
/// </summary>
public class ProjectInfoWorksheetValueMapperTests
{
    private const string ForestryDefinition =
        "{\"options\": [{\"key\": \"PleaseChoose\", \"value\": \"Please choose...\"}, {\"key\": \"FORESTRY\", \"value\": \"Forestry\"}, {\"key\": \"NON_FORESTRY\", \"value\": \"Non-Forestry\"}], \"required\": false}";

    private const string ForestryFocusDefinition =
        "{\"options\": [{\"key\": \"PleaseChoose\", \"value\": \"Please choose...\"}, {\"key\": \"SECONDARY\", \"value\": \"Secondary/Value-Added/Not Mass Timber\"}, {\"key\": \"PRIMARY\", \"value\": \"Primary processing\"}, {\"key\": \"MASS_TIMBER\", \"value\": \"Mass Timber\"}], \"required\": false}";

    private const string YesNoDefinition = "{\"required\": false}";

    [Theory]
    [InlineData("YES", "Yes")]
    [InlineData("NO", "No")]
    [InlineData("yes", "Yes")]
    [InlineData(" No ", "No")]
    [InlineData("true", "Yes")]
    [InlineData("0", "No")]
    public void Should_MapToYesNo_When_AcquisitionIsYesOrNo(string coreValue, string expected)
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.YesNo, YesNoDefinition, coreValue, out var value, out _);

        mapped.ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Fact]
    public void Should_NotMap_When_AcquisitionValueIsUnknown()
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.YesNo, YesNoDefinition, "Maybe", out _, out var reason);

        mapped.ShouldBeFalse();
        reason.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("FORESTRY", "FORESTRY")]
    [InlineData("NON_FORESTRY", "NON_FORESTRY")]
    [InlineData("Non-Forestry", "NON_FORESTRY")]
    [InlineData("non forestry", "NON_FORESTRY")]
    [InlineData("nonForestry", "NON_FORESTRY")]
    [InlineData("Forestry", "FORESTRY")]
    public void Should_MapToOptionKey_When_ForestryIsKeyOrLabel(string coreValue, string expected)
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.SelectList, ForestryDefinition, coreValue, out var value, out _);

        mapped.ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("PRIMARY", "PRIMARY")]
    [InlineData("SECONDARY", "SECONDARY")]
    [InlineData("MASS_TIMBER", "MASS_TIMBER")]
    [InlineData("Mass Timber", "MASS_TIMBER")]
    [InlineData("Primary processing", "PRIMARY")]
    [InlineData("Secondary/Value-Added/Not Mass Timber", "SECONDARY")]
    public void Should_MapToOptionKey_When_ForestryFocusIsKeyOrLabel(string coreValue, string expected)
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.SelectList, ForestryFocusDefinition, coreValue, out var value, out _);

        mapped.ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("TERTIARY")]
    [InlineData("PleaseChoose")]
    [InlineData("Please choose...")]
    public void Should_NotMap_When_SelectListValueMatchesNoRealOption(string coreValue)
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.SelectList, ForestryFocusDefinition, coreValue, out _, out var reason);

        mapped.ShouldBeFalse();
        reason.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Should_NotMap_When_SelectListDefinitionIsMalformed()
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.SelectList, "not json", "FORESTRY", out _, out _);

        mapped.ShouldBeFalse();
    }

    [Fact]
    public void Should_NotMap_When_FieldTypeIsUnsupported()
    {
        var mapped = ProjectInfoWorksheetValueMapper.TryMap(CustomFieldType.Text, "{}", "FORESTRY", out _, out var reason);

        mapped.ShouldBeFalse();
        reason.ShouldContain("Text");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"value\":null}")]
    [InlineData("{\"value\":\"\"}")]
    [InlineData("{\"value\":\"  \"}")]
    [InlineData("{\"value\":\"PleaseChoose\"}")]
    [InlineData("{\"value\":\"Please choose...\"}")]
    [InlineData("not json")]
    public void Should_BeEmpty_When_WorksheetValueHasNoAnswer(string? currentValue)
    {
        ProjectInfoWorksheetValueMapper.IsEmptyWorksheetValue(currentValue).ShouldBeTrue();
    }

    [Theory]
    [InlineData("{\"value\":\"Yes\"}")]
    [InlineData("{\"value\":\"No\"}")]
    [InlineData("{\"value\":\"MASS_TIMBER\"}")]
    [InlineData("{\"value\":true}")]
    public void Should_NotBeEmpty_When_WorksheetValueHasAnswer(string currentValue)
    {
        ProjectInfoWorksheetValueMapper.IsEmptyWorksheetValue(currentValue).ShouldBeFalse();
    }
}
