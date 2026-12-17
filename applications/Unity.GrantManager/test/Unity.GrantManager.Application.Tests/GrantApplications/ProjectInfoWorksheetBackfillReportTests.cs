using Microsoft.Extensions.Localization;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;
using Xunit;

namespace Unity.GrantManager.GrantApplications;

public class ProjectInfoWorksheetBackfillReportTests
{
    /// <summary>Echoes "key|arg1|arg2" so tests can check which message was chosen and with what values.</summary>
    private sealed class EchoLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Join("|", new[] { name }.Concat(arguments.Select(a => a?.ToString() ?? string.Empty))));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static readonly EchoLocalizer L = new();

    private static ProjectInfoWorksheetBackfillResultDto NewResult(bool dryRun) => new()
    {
        DryRun = dryRun,
        FieldsMigrated = new Dictionary<string, int>
        {
            [ProjectInfoWorksheetValueMapper.AcquisitionKey] = 0,
            [ProjectInfoWorksheetValueMapper.ForestryKey] = 0,
            [ProjectInfoWorksheetValueMapper.ForestryFocusKey] = 0,
        }
    };

    [Fact]
    public void Should_SuggestRealRun_When_DryRunFindsValuesToMigrate()
    {
        var result = NewResult(dryRun: true);
        result.ApplicationsScanned = 5;
        result.ApplicationsMigrated = 4;
        result.FieldsMigrated[ProjectInfoWorksheetValueMapper.AcquisitionKey] = 3;
        result.FieldsMigrated[ProjectInfoWorksheetValueMapper.ForestryKey] = 4;
        result.FieldsMigrated[ProjectInfoWorksheetValueMapper.ForestryFocusKey] = 2;

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        result.Summary.ShouldBe([
            "ProjectInfoBackfill:Summary:DryRun",
            "ProjectInfoBackfill:Summary:Scanned|5",
            "ProjectInfoBackfill:Summary:WouldMigrate|4|3|4|2"
        ]);
        result.NextSteps.ShouldBe(["ProjectInfoBackfill:Next:RunForReal"]);
    }

    [Fact]
    public void Should_SuggestConfirmDryRun_When_RealRunMigratedValues()
    {
        var result = NewResult(dryRun: false);
        result.ApplicationsScanned = 2;
        result.ApplicationsMigrated = 2;

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        result.Summary[0].ShouldBe("ProjectInfoBackfill:Summary:RealRun");
        result.Summary.ShouldContain(s => s.StartsWith("ProjectInfoBackfill:Summary:Migrated|2"));
        result.NextSteps.ShouldBe(["ProjectInfoBackfill:Next:Confirm"]);
    }

    [Fact]
    public void Should_ReportDone_When_NothingLeftAndNoIssues()
    {
        var result = NewResult(dryRun: true);
        result.ApplicationsScanned = 3;
        result.ApplicationsAlreadyPopulated = 3;

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        result.Summary.ShouldContain("ProjectInfoBackfill:Summary:AlreadyPopulated|3");
        result.NextSteps.ShouldBe(["ProjectInfoBackfill:Next:Done"]);
    }

    [Fact]
    public void Should_ListEveryIssue_When_RunHasProblems()
    {
        var result = NewResult(dryRun: false);
        result.ApplicationsScanned = 10;
        result.FormVersionsWithoutWorksheet =
        [
            new FormVersionWithoutWorksheetDto { FormVersionId = Guid.NewGuid(), ApplicationCount = 3 },
            new FormVersionWithoutWorksheetDto { FormVersionId = Guid.NewGuid(), ApplicationCount = 2 }
        ];
        result.UnmappedValues = [new UnmappedValueDto(), new UnmappedValueDto()];
        result.ApplicationsWithoutFormVersion = [Guid.NewGuid()];
        result.Failures = [new FailedApplicationDto()];

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        result.NextSteps.ShouldBe([
            "ProjectInfoBackfill:Next:LinkWorksheet|5|2",
            "ProjectInfoBackfill:Next:Unmapped|2",
            "ProjectInfoBackfill:Next:NoFormVersion|1",
            "ProjectInfoBackfill:Next:Failures|1"
        ]);
    }

    [Fact]
    public void Should_OnlyExplainSkip_When_TenantSkipped()
    {
        var result = NewResult(dryRun: true);
        result.SkippedReason = "Flex is off";

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        result.Summary.ShouldBe(["ProjectInfoBackfill:Summary:DryRun", "ProjectInfoBackfill:Summary:Skipped|Flex is off"]);
        result.NextSteps.ShouldBeEmpty();
    }

    [Fact]
    public void Should_HaveEnglishText_When_ReportKeyUsed()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "Unity.GrantManager.Domain.Shared", "Localization", "GrantManager", "en.json");
        var texts = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement.GetProperty("texts");

        string[] keys =
        [
            "ProjectInfoBackfill:Skipped:FlexDisabled",
            "ProjectInfoBackfill:Summary:DryRun", "ProjectInfoBackfill:Summary:RealRun", "ProjectInfoBackfill:Summary:Skipped",
            "ProjectInfoBackfill:Summary:Scanned", "ProjectInfoBackfill:Summary:WouldMigrate", "ProjectInfoBackfill:Summary:Migrated",
            "ProjectInfoBackfill:Summary:AlreadyPopulated",
            "ProjectInfoBackfill:Next:LinkWorksheet", "ProjectInfoBackfill:Next:Unmapped", "ProjectInfoBackfill:Next:NoFormVersion",
            "ProjectInfoBackfill:Next:Failures", "ProjectInfoBackfill:Next:RunForReal", "ProjectInfoBackfill:Next:Confirm",
            "ProjectInfoBackfill:Next:Done"
        ];

        foreach (var key in keys)
        {
            texts.TryGetProperty(key, out var value).ShouldBeTrue(key);
            value.GetString().ShouldNotBeNullOrWhiteSpace(key);
        }
    }
}
