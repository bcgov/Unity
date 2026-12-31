using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// The regular working hours, expressed in local time. Everything outside them is off-hours.
/// </summary>
public class RegularHoursSchedule
{
    private readonly TimeZoneInfo _timeZone;

    public TimeOnly Start { get; }
    public TimeOnly End { get; }
    public IReadOnlyList<DayOfWeek> WorkingDays { get; }

    public RegularHoursSchedule(TimeOnly start, TimeOnly end, IEnumerable<DayOfWeek> workingDays, TimeZoneInfo timeZone)
    {
        if (start >= end)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.RegularHoursStartMustBeBeforeEnd);
        }

        Start = start;
        End = end;
        WorkingDays = workingDays.Distinct().OrderBy(day => day).ToArray();
        _timeZone = Check.NotNull(timeZone, nameof(timeZone));

        if (WorkingDays.Count == 0)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.RegularHoursWorkingDayRequired);
        }
    }

    /// <summary>
    /// Returns the off-hours period containing the given instant, or null when it is within regular hours.
    /// Nights run from the end of one day to the start of the next. The daytime of a non-working day
    /// is a period of its own.
    /// </summary>
    public OffHoursPeriod? GetOffHoursPeriod(DateTime utcTime)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcTime, DateTimeKind.Utc), _timeZone);
        var date = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);

        if (time < Start)
        {
            return CreatePeriod(date.AddDays(-1), End, date, Start);
        }

        if (time >= End)
        {
            return CreatePeriod(date, End, date.AddDays(1), Start);
        }

        return WorkingDays.Contains(local.DayOfWeek)
            ? null
            : CreatePeriod(date, Start, date, End);
    }

    private OffHoursPeriod CreatePeriod(DateOnly startDate, TimeOnly startTime, DateOnly endDate, TimeOnly endTime)
    {
        return new OffHoursPeriod(ToUtc(startDate, startTime, _timeZone), ToUtc(endDate, endTime, _timeZone));
    }

    /// <summary>
    /// Converts a local date and time to UTC.
    /// </summary>
    public static DateTime ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);

        var utc = Convert(local);

        // Clocks skip an hour in spring, so a boundary inside that hour does not exist and converts back to another time.
        // TimeZoneInfo.IsInvalidTime does not detect this reliably on Linux.
        return TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone) == local ? utc : Convert(local.AddHours(1));

        DateTime Convert(DateTime value) => DateTime.SpecifyKind(value - timeZone.GetUtcOffset(value), DateTimeKind.Utc);
    }
}
