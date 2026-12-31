using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Unity.Modules.Shared.Permissions;
using Volo.Abp;

namespace Unity.GrantManager.AccessLogs;

[Authorize(IdentityConsts.ITAdminOrITOperationsPolicyName)]
public class OffHoursAccessReportAppService(OffHoursAccessReportService reportService)
    : GrantManagerAppService, IOffHoursAccessReportAppService
{
    public virtual async Task SendTestAsync()
    {
        if (!await reportService.SendTestAsync())
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.OffHoursReportNotSent);
        }
    }
}
