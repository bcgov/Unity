using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Unity.GrantManager.AccessLogs;

public interface IOffHoursAccessLogRepository : IRepository<OffHoursAccessLog, Guid>
{
    /// <summary>
    /// Adds the activity to the existing record of its user, tenant and period.
    /// Returns false when there is no such record yet.
    /// </summary>
    Task<bool> TryAddToExistingAsync(OffHoursActivity activity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the records of periods that ended before the cutoff.
    /// </summary>
    Task<int> DeleteOlderThanAsync(DateTime cutoffDate, CancellationToken cancellationToken = default);
}
