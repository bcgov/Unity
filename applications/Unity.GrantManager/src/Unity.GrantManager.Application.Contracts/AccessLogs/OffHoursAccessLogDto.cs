using System;
using Volo.Abp.Application.Dtos;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// An off-hours access record. Times are already formatted in BC Pacific time, because browsers
/// with outdated time zone data show BC times an hour off.
/// </summary>
public class OffHoursAccessLogDto : EntityDto<Guid>
{
    public string UserName { get; set; } = string.Empty;
    public string? TenantName { get; set; }
    public string PeriodStart { get; set; } = string.Empty;
    public string PeriodEnd { get; set; } = string.Empty;
    public string FirstSeen { get; set; } = string.Empty;
    public string LastSeen { get; set; } = string.Empty;
    public int RequestCount { get; set; }
    public string? ClientIpAddress { get; set; }
}
