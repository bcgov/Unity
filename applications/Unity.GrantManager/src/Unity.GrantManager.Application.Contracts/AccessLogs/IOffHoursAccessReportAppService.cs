using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Unity.GrantManager.AccessLogs;

public interface IOffHoursAccessReportAppService : IApplicationService
{
    /// <summary>
    /// Emails the last 7 days, including the current period, to the saved recipients.
    /// The weekly schedule is not affected.
    /// </summary>
    Task SendTestAsync();
}
