using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Unity.GrantManager.AccessLogs;
using Unity.GrantManager.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Unity.GrantManager.Repositories;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IOffHoursAccessLogRepository))]
public class OffHoursAccessLogRepository(IDbContextProvider<GrantManagerDbContext> dbContextProvider)
    : EfCoreRepository<GrantManagerDbContext, OffHoursAccessLog, Guid>(dbContextProvider), IOffHoursAccessLogRepository
{
    public virtual async Task<bool> TryAddToExistingAsync(OffHoursActivity activity, CancellationToken cancellationToken = default)
    {
        // A single update statement, so that several web servers can add to the same record safely
        var dbSet = await GetDbSetAsync();
        var updated = await dbSet
            .Where(x => x.UserId == activity.UserId
                && x.TenantId == activity.TenantId
                && x.PeriodStart == activity.Period.StartUtc)
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.RequestCount, x => x.RequestCount + activity.RequestCount)
                .SetProperty(x => x.FirstSeen, x => x.FirstSeen < activity.FirstSeen ? x.FirstSeen : activity.FirstSeen)
                .SetProperty(x => x.ClientIpAddress, x => x.LastSeen > activity.LastSeen ? x.ClientIpAddress : activity.ClientIpAddress)
                .SetProperty(x => x.LastSeen, x => x.LastSeen > activity.LastSeen ? x.LastSeen : activity.LastSeen),
                GetCancellationToken(cancellationToken));

        return updated > 0;
    }

    public virtual async Task<int> DeleteOlderThanAsync(DateTime cutoffDate, CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet
            .Where(x => x.PeriodEnd < cutoffDate)
            .ExecuteDeleteAsync(GetCancellationToken(cancellationToken));
    }
}
