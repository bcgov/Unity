using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.DependencyInjection;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// Collects off-hours activity in memory so that requests never wait for the database.
/// Nothing is collected until a schedule is set.
/// </summary>
public class OffHoursActivityBuffer : ISingletonDependency
{
    private readonly object _lock = new();
    private Dictionary<(Guid UserId, Guid? TenantId, DateTime PeriodStart), OffHoursActivity> _activities = [];
    private volatile RegularHoursSchedule? _schedule;

    /// <summary>
    /// Sets the regular hours to apply to new activity, or null to stop collecting.
    /// </summary>
    public void SetSchedule(RegularHoursSchedule? schedule)
    {
        _schedule = schedule;
    }

    /// <summary>
    /// Returns the schedule and period when activity at the given instant must be collected.
    /// </summary>
    public (RegularHoursSchedule Schedule, OffHoursPeriod Period)? FindOffHoursPeriod(DateTime utcTime)
    {
        var schedule = _schedule;
        return schedule?.GetOffHoursPeriod(utcTime) is { } period ? (schedule, period) : null;
    }

    public void Add(OffHoursActivity activity)
    {
        var key = (activity.UserId, activity.TenantId, activity.Period.StartUtc);
        lock (_lock)
        {
            _activities[key] = _activities.TryGetValue(key, out var existing)
                ? existing.Merge(activity)
                : activity;
        }
    }

    /// <summary>
    /// Removes and returns everything collected so far.
    /// </summary>
    public IReadOnlyList<OffHoursActivity> TakeAll()
    {
        lock (_lock)
        {
            var activities = _activities.Values.ToArray();
            _activities = [];
            return activities;
        }
    }
}
