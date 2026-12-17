using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

/// <summary>
/// One-off migration: copies the retired core Project Info fields (Acquisition, Forestry,
/// Forestry Focus) into the tenant's "Project Info" worksheet instances.
/// Remove once the backfill has been run and verified in every environment.
/// Exposed as an ABP auto API (POST /api/app/project-info-worksheet-backfill/run): callable from
/// Swagger by a signed-in user who holds the Application Forms permission in the target tenant.
/// </summary>
public interface IProjectInfoWorksheetBackfillAppService : IApplicationService
{
    /// <summary>
    /// Backfill one tenant: <paramref name="tenantId"/>, else <paramref name="tenantName"/>, else the
    /// tenant the user is signed in to. Defaults to a dry run that only reports what would be written.
    /// Never overwrites a worksheet value that is already set, so it is safe to rerun.
    /// </summary>
    Task<ProjectInfoWorksheetBackfillResultDto> RunAsync(Guid? tenantId = null, string? tenantName = null, bool dryRun = true);
}
