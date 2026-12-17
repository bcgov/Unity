using Microsoft.Extensions.Localization;
using System.Collections.Generic;
using System.Linq;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

/// <summary>
/// Fills the plain-language Summary and NextSteps of a backfill result from its counts, so whoever
/// runs it from Swagger can read the report without knowing what each field means.
/// </summary>
internal static class ProjectInfoWorksheetBackfillReport
{
    public static void Describe(ProjectInfoWorksheetBackfillResultDto result, IStringLocalizer l)
    {
        result.Summary.Clear();
        result.NextSteps.Clear();

        result.Summary.Add(l[result.DryRun ? "ProjectInfoBackfill:Summary:DryRun" : "ProjectInfoBackfill:Summary:RealRun"]);

        if (!string.IsNullOrEmpty(result.SkippedReason))
        {
            result.Summary.Add(l["ProjectInfoBackfill:Summary:Skipped", result.SkippedReason]);
            return;
        }

        result.Summary.Add(l["ProjectInfoBackfill:Summary:Scanned", result.ApplicationsScanned]);
        result.Summary.Add(l[result.DryRun ? "ProjectInfoBackfill:Summary:WouldMigrate" : "ProjectInfoBackfill:Summary:Migrated",
            result.ApplicationsMigrated,
            result.FieldsMigrated.GetValueOrDefault(ProjectInfoWorksheetValueMapper.AcquisitionKey),
            result.FieldsMigrated.GetValueOrDefault(ProjectInfoWorksheetValueMapper.ForestryKey),
            result.FieldsMigrated.GetValueOrDefault(ProjectInfoWorksheetValueMapper.ForestryFocusKey)]);

        if (result.ApplicationsAlreadyPopulated > 0)
        {
            result.Summary.Add(l["ProjectInfoBackfill:Summary:AlreadyPopulated", result.ApplicationsAlreadyPopulated]);
        }

        if (result.FormVersionsWithoutWorksheet.Count > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:LinkWorksheet",
                result.FormVersionsWithoutWorksheet.Sum(f => f.ApplicationCount),
                result.FormVersionsWithoutWorksheet.Count]);
        }

        if (result.UnmappedValues.Count > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:Unmapped", result.UnmappedValues.Count]);
        }

        if (result.ApplicationsWithoutFormVersion.Count > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:NoFormVersion", result.ApplicationsWithoutFormVersion.Count]);
        }

        if (result.Failures.Count > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:Failures", result.Failures.Count]);
        }

        if (result.DryRun && result.ApplicationsMigrated > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:RunForReal"]);
        }
        else if (!result.DryRun && result.ApplicationsMigrated > 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:Confirm"]);
        }
        else if (result.NextSteps.Count == 0)
        {
            result.NextSteps.Add(l["ProjectInfoBackfill:Next:Done"]);
        }
    }
}
