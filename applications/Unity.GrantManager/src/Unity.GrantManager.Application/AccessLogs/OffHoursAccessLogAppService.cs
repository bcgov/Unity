using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Unity.Modules.Shared.Permissions;
using Unity.Modules.Shared.Utils;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;

namespace Unity.GrantManager.AccessLogs;

[Authorize(IdentityConsts.ITOperationsPolicyName)]
public class OffHoursAccessLogAppService(
    IOffHoursAccessLogRepository repository,
    IDataFilter dataFilter) : GrantManagerAppService, IOffHoursAccessLogAppService
{
    public virtual async Task<PagedResultDto<OffHoursAccessLogDto>> GetListAsync(GetOffHoursAccessLogsInput input)
    {
        // IT Operations see every tenant, whichever one they are signed in to
        using (dataFilter.Disable<IMultiTenant>())
        {
            var query = await repository.GetQueryableAsync();
            if (input.FromDate is { } fromDate)
            {
                var from = RegularHoursSchedule.ToUtc(fromDate, TimeOnly.MinValue, DateTimeExtensions.PacificTimeZone);
                query = query.Where(log => log.LastSeen >= from);
            }

            if (input.ToDate is { } toDate)
            {
                var before = RegularHoursSchedule.ToUtc(toDate.AddDays(1), TimeOnly.MinValue, DateTimeExtensions.PacificTimeZone);
                query = query.Where(log => log.FirstSeen < before);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim().ToLower();
                query = query.Where(log => log.UserName.ToLower().Contains(filter)
                    || (log.TenantName != null && log.TenantName.ToLower().Contains(filter)));
            }

            var totalCount = await AsyncExecuter.CountAsync(query);
            var logs = await AsyncExecuter.ToListAsync(
                ApplySorting(query, input.Sorting).Skip(input.SkipCount).Take(input.MaxResultCount));

            return new PagedResultDto<OffHoursAccessLogDto>(totalCount, logs.Select(MapToDto).ToList());
        }
    }

    // Only known columns can be sorted, whatever the client asks for
    private static IOrderedQueryable<OffHoursAccessLog> ApplySorting(IQueryable<OffHoursAccessLog> query, string? sorting)
    {
        var parts = (sorting ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var descending = parts.Length < 2 || parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);

        return parts.FirstOrDefault()?.ToLowerInvariant() switch
        {
            "username" => Sort(query, log => log.UserName, descending),
            "tenantname" => Sort(query, log => log.TenantName, descending),
            "periodstart" => Sort(query, log => log.PeriodStart, descending),
            "firstseen" => Sort(query, log => log.FirstSeen, descending),
            "requestcount" => Sort(query, log => log.RequestCount, descending),
            "clientipaddress" => Sort(query, log => log.ClientIpAddress, descending),
            _ => Sort(query, log => log.LastSeen, descending)
        };
    }

    // The ID keeps pages stable when several records share a value
    private static IOrderedQueryable<OffHoursAccessLog> Sort<TKey>(
        IQueryable<OffHoursAccessLog> query, Expression<Func<OffHoursAccessLog, TKey>> key, bool descending)
    {
        return (descending ? query.OrderByDescending(key) : query.OrderBy(key)).ThenBy(log => log.Id);
    }

    private static OffHoursAccessLogDto MapToDto(OffHoursAccessLog log) => new()
    {
        Id = log.Id,
        UserName = log.UserName,
        TenantName = log.TenantName,
        PeriodStart = DateTimeExtensions.FormatPacificTime(log.PeriodStart),
        PeriodEnd = DateTimeExtensions.FormatPacificTime(log.PeriodEnd),
        FirstSeen = DateTimeExtensions.FormatPacificTime(log.FirstSeen),
        LastSeen = DateTimeExtensions.FormatPacificTime(log.LastSeen),
        RequestCount = log.RequestCount,
        ClientIpAddress = log.ClientIpAddress
    };
}
