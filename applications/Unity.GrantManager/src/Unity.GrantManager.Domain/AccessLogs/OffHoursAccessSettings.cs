using System;
using System.Collections.Generic;
using Unity.Modules.Shared.Utils;

namespace Unity.GrantManager.AccessLogs;

public record OffHoursAccessSettings(
    bool RecordingEnabled,
    RegularHoursSchedule RegularHours,
    bool WeeklyReportEnabled,
    DayOfWeek ReportDay,
    TimeOnly ReportTime,
    IReadOnlyList<string> ReportRecipients)
{
    /// <summary>
    /// Returns the latest scheduled report time that is not after the given instant.
    /// </summary>
    public DateTime GetLatestReportTime(DateTime utcTime)
    {
        var timeZone = DateTimeExtensions.PacificTimeZone;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcTime, DateTimeKind.Utc), timeZone));
        var reportDate = today.AddDays(-(((int)today.DayOfWeek - (int)ReportDay + 7) % 7));
        var reportTime = RegularHoursSchedule.ToUtc(reportDate, ReportTime, timeZone);

        return reportTime <= utcTime
            ? reportTime
            : RegularHoursSchedule.ToUtc(reportDate.AddDays(-7), ReportTime, timeZone);
    }
}
