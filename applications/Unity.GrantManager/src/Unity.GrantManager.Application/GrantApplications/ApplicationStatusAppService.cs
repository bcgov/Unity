using Microsoft.AspNetCore.Authorization;
using Unity.GrantManager.Permissions;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Volo.Abp.Application.Services;
using Volo.Abp.DependencyInjection;

namespace Unity.GrantManager.GrantApplications;

[Authorize]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ApplicationStatusAppService), typeof(IApplicationStatusService))]
public class ApplicationStatusAppService : ApplicationService, IApplicationStatusService
{
    private readonly IApplicationStatusRepository _applicationStatusRepository;

    public ApplicationStatusAppService(IApplicationStatusRepository repository)
    {
        _applicationStatusRepository = repository;
    }

    public virtual async Task<IList<ApplicationStatusDto>> GetListAsync()
    {        
        var statuses = await _applicationStatusRepository.GetListAsync();

        return ObjectMapper.Map<List<ApplicationStatus>, List<ApplicationStatusDto>>(statuses.OrderBy(s => s.StatusCode).ToList());
    }

    public virtual async Task<IList<ApplicantPortalStatusDto>> GetApplicantPortalStatusListAsync()
    {
        var statuses = await _applicationStatusRepository.GetListAsync();

        return ObjectMapper.Map<List<ApplicationStatus>, List<ApplicantPortalStatusDto>>(statuses.OrderBy(s => s.StatusCode).ToList());
    }

    [Authorize(UnitySettingManagementPermissions.ApplicantPortal)]
    public virtual async Task UpdateExternalStatusLabelsAsync(UpdateApplicationStatusExternalLabelsDto input)
    {
        // Load all statuses in a single query by IDs
        var statusIds = input.Statuses.Select(s => s.Id).ToList();
        var statuses = await _applicationStatusRepository.GetListAsync(s => statusIds.Contains(s.Id));
        var statusMap = statuses.ToDictionary(s => s.Id);

        foreach (var statusDto in input.Statuses)
        {
            if (statusMap.TryGetValue(statusDto.Id, out var status))
            {
                status.ExternalStatus = statusDto.ExternalStatus;
                status.NotifiedStatus = string.IsNullOrWhiteSpace(statusDto.NotifiedStatus) ? null : statusDto.NotifiedStatus;
                await _applicationStatusRepository.UpdateAsync(status);
            }
        }
    }
}