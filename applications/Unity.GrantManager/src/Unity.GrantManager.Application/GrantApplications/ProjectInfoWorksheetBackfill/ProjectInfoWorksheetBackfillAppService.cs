using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Flex.Domain.Services;
using Unity.Flex.Domain.WorksheetInstances;
using Unity.Flex.Domain.Worksheets;
using Unity.Flex.WorksheetInstances;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Flex;
using Unity.Modules.Shared.Correlation;
using Volo.Abp.Features;
using Volo.Abp.Uow;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

/// <summary>
/// One-off migration of the retired core Project Info fields (Application.Acquisition, Forestry,
/// ForestryFocus) into the "Project Info" worksheet linked to each application's form version.
/// The core columns are left untouched, so the migration can be rerun or investigated.
///
/// Writes go straight through <see cref="WorksheetsManager.PersistWorksheetData"/> rather than the
/// PersistWorksheetIntanceValuesEto event: the event handler silently drops the write when the
/// caller lacks the custom field update permission, which the person running this may not hold.
/// The manager also rebuilds the instance CurrentValue and ReportData, exactly as a UI save does.
///
/// Exposed as an ABP auto API, like the other app services: a signed-in user runs it from Swagger
/// for a tenant given by id or name (or their current tenant). They must hold the Application Forms
/// permission in that tenant: see <see cref="ProjectInfoWorksheetBackfillTenantAuthorizer"/>.
///
/// Remove this service once the backfill has been run and verified in every environment.
/// </summary>
[Authorize]
public class ProjectInfoWorksheetBackfillAppService(
    IApplicationRepository applicationRepository,
    IApplicationFormSubmissionRepository applicationFormSubmissionRepository,
    IWorksheetRepository worksheetRepository,
    IWorksheetInstanceRepository worksheetInstanceRepository,
    WorksheetsManager worksheetsManager,
    ProjectInfoWorksheetBackfillTenantAuthorizer tenantAuthorizer)
    : GrantManagerAppService, IProjectInfoWorksheetBackfillAppService
{
    private const string FlexFeatureName = "Unity.Flex";

    private sealed record Candidate(Guid ApplicationId, string? Acquisition, string? Forestry, string? ForestryFocus,
        Guid? ApplicationFormVersionId);

    [Authorize]
    public virtual async Task<ProjectInfoWorksheetBackfillResultDto> RunAsync(Guid? tenantId = null, string? tenantName = null, bool dryRun = true)
    {
        var targetTenantId = await tenantAuthorizer.ResolveAuthorizedTenantIdAsync(tenantId, tenantName);
        using (CurrentTenant.Change(targetTenantId))
        {
            return await RunForCurrentTenantAsync(targetTenantId, dryRun);
        }
    }

    private async Task<ProjectInfoWorksheetBackfillResultDto> RunForCurrentTenantAsync(Guid tenantId, bool dryRun)
    {
        var result = new ProjectInfoWorksheetBackfillResultDto { TenantId = tenantId, DryRun = dryRun };
        foreach (var key in ProjectInfoWorksheetValueMapper.FieldKeys)
        {
            result.FieldsMigrated[key] = 0;
            result.FieldsAlreadyPopulated[key] = 0;
        }

        if (!await FeatureChecker.IsEnabledAsync(FlexFeatureName))
        {
            result.SkippedReason = L["ProjectInfoBackfill:Skipped:FlexDisabled"];
            ProjectInfoWorksheetBackfillReport.Describe(result, L);
            return result;
        }

        var candidates = await GetCandidatesAsync();
        result.ApplicationsScanned = candidates.Count;

        var worksheetCache = new Dictionary<Guid, Worksheet?>();
        var formVersionsWithoutWorksheet = new Dictionary<Guid, int>();

        foreach (var candidate in candidates)
        {
            // Only the submission's own ApplicationFormVersionId counts: the Details page resolves the
            // worksheet from it alone, so a value written via any other form version would never show.
            var formVersionId = candidate.ApplicationFormVersionId;
            if (formVersionId == null)
            {
                result.ApplicationsWithoutFormVersion.Add(candidate.ApplicationId);
                continue;
            }

            if (!worksheetCache.TryGetValue(formVersionId.Value, out var worksheet))
            {
                worksheet = await FindProjectInfoWorksheetAsync(formVersionId.Value);
                worksheetCache[formVersionId.Value] = worksheet;
            }

            if (worksheet == null)
            {
                formVersionsWithoutWorksheet[formVersionId.Value] = formVersionsWithoutWorksheet.GetValueOrDefault(formVersionId.Value) + 1;
                continue;
            }

            await BackfillApplicationAsync(candidate, formVersionId.Value, worksheet, dryRun, result);
        }

        result.FormVersionsWithoutWorksheet = formVersionsWithoutWorksheet
            .Select(kv => new FormVersionWithoutWorksheetDto { FormVersionId = kv.Key, ApplicationCount = kv.Value })
            .ToList();

        ProjectInfoWorksheetBackfillReport.Describe(result, L);

        Logger.LogInformation(
            "Project Info worksheet backfill (dryRun={DryRun}) for tenant {TenantId}: scanned {Scanned}, migrated {Migrated}, already populated {AlreadyPopulated}, " +
            "no form version {NoFormVersion}, form versions without worksheet {NoWorksheet}, unmapped values {Unmapped}, failures {Failures}",
            dryRun, tenantId, result.ApplicationsScanned, result.ApplicationsMigrated, result.ApplicationsAlreadyPopulated,
            result.ApplicationsWithoutFormVersion.Count, result.FormVersionsWithoutWorksheet.Count, result.UnmappedValues.Count, result.Failures.Count);

        return result;
    }

    private async Task<List<Candidate>> GetCandidatesAsync()
    {
        var applications = await applicationRepository.GetQueryableAsync();
        var submissions = await applicationFormSubmissionRepository.GetQueryableAsync();

        var query =
            from a in applications
            where (a.Acquisition != null && a.Acquisition.Trim() != "")
                || (a.Forestry != null && a.Forestry.Trim() != "")
                || (a.ForestryFocus != null && a.ForestryFocus.Trim() != "")
            join s in submissions on a.Id equals s.ApplicationId into appSubmissions
            from s in appSubmissions.DefaultIfEmpty()
            select new
            {
                a.Id,
                a.Acquisition,
                a.Forestry,
                a.ForestryFocus,
                ApplicationFormVersionId = s == null ? null : s.ApplicationFormVersionId,
            };

        var rows = await AsyncExecuter.ToListAsync(query);

        // An application has one submission; guard against duplicates anyway.
        return rows
            .GroupBy(r => r.Id)
            .Select(g => g.OrderByDescending(r => r.ApplicationFormVersionId.HasValue).First())
            .Select(r => new Candidate(r.Id, r.Acquisition, r.Forestry, r.ForestryFocus, r.ApplicationFormVersionId))
            .ToList();
    }

    /// <summary>
    /// The worksheet linked to the form version's Project Info tab that carries the most of the three
    /// field keys. Matching on keys rather than the worksheet name keeps this working for a cloned
    /// "projectinfo-v2".
    /// </summary>
    private async Task<Worksheet?> FindProjectInfoWorksheetAsync(Guid formVersionId)
    {
        var worksheets = await worksheetRepository.GetListByCorrelationAnchorAsync(
            formVersionId, CorrelationConsts.FormVersion, FlexConsts.ProjectInfoUiAnchor, true);

        return worksheets
            .Select(w => new
            {
                Worksheet = w,
                Matches = w.Sections.SelectMany(s => s.Fields).Count(f => ProjectInfoWorksheetValueMapper.FieldKeys.Contains(f.Key))
            })
            .Where(x => x.Matches > 0)
            .OrderByDescending(x => x.Matches)
            .Select(x => x.Worksheet)
            .FirstOrDefault();
    }

    private async Task BackfillApplicationAsync(Candidate candidate, Guid formVersionId, Worksheet worksheet, bool dryRun,
        ProjectInfoWorksheetBackfillResultDto result)
    {
        var instance = await worksheetInstanceRepository.GetByCorrelationAnchorWorksheetAsync(
            candidate.ApplicationId, CorrelationConsts.Application, worksheet.Id, FlexConsts.ProjectInfoUiAnchor, true);

        var fields = worksheet.Sections.SelectMany(s => s.Fields).ToList();
        var coreValues = new Dictionary<string, string?>
        {
            [ProjectInfoWorksheetValueMapper.AcquisitionKey] = candidate.Acquisition,
            [ProjectInfoWorksheetValueMapper.ForestryKey] = candidate.Forestry,
            [ProjectInfoWorksheetValueMapper.ForestryFocusKey] = candidate.ForestryFocus,
        };

        var customFields = new Dictionary<string, string>();
        var migratedKeys = new List<string>();
        var alreadyPopulated = 0;
        var nonEmpty = 0;

        foreach (var (key, coreValue) in coreValues)
        {
            if (string.IsNullOrWhiteSpace(coreValue))
            {
                continue;
            }

            nonEmpty++;
            var field = fields.Find(f => f.Key == key);
            if (field == null)
            {
                AddUnmapped(result, candidate.ApplicationId, key, coreValue, $"Worksheet {worksheet.Name} has no field with key {key}");
                continue;
            }

            var existing = instance?.Values.FirstOrDefault(v => v.CustomFieldId == field.Id);
            if (existing != null && !ProjectInfoWorksheetValueMapper.IsEmptyWorksheetValue(existing.CurrentValue))
            {
                alreadyPopulated++;
                result.FieldsAlreadyPopulated[key]++;
                continue;
            }

            if (!ProjectInfoWorksheetValueMapper.TryMap(field.Type, field.Definition, coreValue, out var worksheetValue, out var reason))
            {
                AddUnmapped(result, candidate.ApplicationId, key, coreValue, reason);
                continue;
            }

            // Key format parsed by WorksheetsManagerExtensions.BuildFields: {FieldName}.{UiAnchor}.{FieldId}
            customFields[$"{field.Name}.{FlexConsts.ProjectInfoUiAnchor}.{field.Id}"] = worksheetValue;
            migratedKeys.Add(key);
        }

        if (customFields.Count == 0)
        {
            if (nonEmpty > 0 && alreadyPopulated == nonEmpty)
            {
                result.ApplicationsAlreadyPopulated++;
            }
            return;
        }

        if (!dryRun)
        {
            try
            {
                using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
                await worksheetsManager.PersistWorksheetData(new PersistWorksheetIntanceValuesEto
                {
                    InstanceCorrelationId = candidate.ApplicationId,
                    InstanceCorrelationProvider = CorrelationConsts.Application,
                    SheetCorrelationId = formVersionId,
                    SheetCorrelationProvider = CorrelationConsts.FormVersion,
                    UiAnchor = FlexConsts.ProjectInfoUiAnchor,
                    CustomFields = customFields,
                    WorksheetId = worksheet.Id
                });
                await uow.CompleteAsync();
            }
            catch (Exception ex)
            {
                // One-off migration: record the failure and keep going so one bad row doesn't stop the tenant.
                Logger.LogError(ex, "Project Info worksheet backfill failed for application {ApplicationId}", candidate.ApplicationId);
                result.Failures.Add(new FailedApplicationDto { ApplicationId = candidate.ApplicationId, Error = ex.Message });
                return;
            }
        }

        result.ApplicationsMigrated++;
        foreach (var key in migratedKeys)
        {
            result.FieldsMigrated[key]++;
        }
    }

    private static void AddUnmapped(ProjectInfoWorksheetBackfillResultDto result, Guid applicationId, string key, string coreValue, string reason)
    {
        result.UnmappedValues.Add(new UnmappedValueDto
        {
            ApplicationId = applicationId,
            FieldKey = key,
            CoreValue = coreValue,
            Reason = reason
        });
    }
}
