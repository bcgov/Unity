using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// Summarizes one user's activity in one tenant during one off-hours period.
/// </summary>
public class OffHoursAccessLog : BasicAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public string? TenantName { get; private set; }
    public Guid UserId { get; private set; }
    public string UserName { get; private set; } = string.Empty;
    public DateTime PeriodStart { get; private set; }
    public DateTime PeriodEnd { get; private set; }
    public DateTime FirstSeen { get; private set; }
    public DateTime LastSeen { get; private set; }
    public int RequestCount { get; private set; }

    /// <summary>
    /// The most recent client address seen in the period.
    /// </summary>
    public string? ClientIpAddress { get; private set; }

    // The regular hours in effect when the access was recorded, since they are configurable
    public TimeOnly RegularHoursStart { get; private set; }
    public TimeOnly RegularHoursEnd { get; private set; }
    public string WorkingDays { get; private set; } = string.Empty;

    protected OffHoursAccessLog()
    {
        /* This constructor is for ORMs to be used while getting the entity from database. */
    }

    public OffHoursAccessLog(Guid id, OffHoursActivity activity)
        : base(id)
    {
        TenantId = activity.TenantId;
        TenantName = activity.TenantName.TruncateWithPostfix(OffHoursAccessLogConsts.MaxTenantNameLength);
        UserId = activity.UserId;
        UserName = activity.UserName.TruncateWithPostfix(OffHoursAccessLogConsts.MaxUserNameLength)!;
        PeriodStart = activity.Period.StartUtc;
        PeriodEnd = activity.Period.EndUtc;
        FirstSeen = activity.FirstSeen;
        LastSeen = activity.LastSeen;
        RequestCount = activity.RequestCount;
        ClientIpAddress = activity.ClientIpAddress;
        RegularHoursStart = activity.Schedule.Start;
        RegularHoursEnd = activity.Schedule.End;
        WorkingDays = string.Join(",", activity.Schedule.WorkingDays);
    }
}
