using System;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// A user's activity in one tenant and one off-hours period that has not been saved yet.
/// </summary>
public record OffHoursActivity(
    Guid UserId,
    string UserName,
    Guid? TenantId,
    string? TenantName,
    OffHoursPeriod Period,
    RegularHoursSchedule Schedule,
    DateTime FirstSeen,
    DateTime LastSeen,
    int RequestCount,
    string? ClientIpAddress)
{
    /// <summary>
    /// Combines two activities of the same user, tenant and period.
    /// </summary>
    public OffHoursActivity Merge(OffHoursActivity other)
    {
        var latest = other.LastSeen >= LastSeen ? other : this;
        return latest with
        {
            FirstSeen = FirstSeen < other.FirstSeen ? FirstSeen : other.FirstSeen,
            RequestCount = RequestCount + other.RequestCount
        };
    }
}
