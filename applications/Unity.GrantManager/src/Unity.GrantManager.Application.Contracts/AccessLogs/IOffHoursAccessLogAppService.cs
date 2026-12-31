using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Unity.GrantManager.AccessLogs;

public interface IOffHoursAccessLogAppService : IApplicationService
{
    Task<PagedResultDto<OffHoursAccessLogDto>> GetListAsync(GetOffHoursAccessLogsInput input);
}
