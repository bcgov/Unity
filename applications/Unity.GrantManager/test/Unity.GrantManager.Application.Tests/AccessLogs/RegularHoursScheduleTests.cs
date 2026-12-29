using System;
using System.Globalization;
using Shouldly;
using Unity.Modules.Shared.Utils;
using Volo.Abp;
using Xunit;

namespace Unity.GrantManager.AccessLogs;

public class RegularHoursScheduleTests
{
    private static readonly TimeZoneInfo Vancouver = DateTimeExtensions.PacificTimeZone;

    private static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    // 2026-07-06 is a Monday
    [Theory]
    [InlineData("2026-07-06 05:59:59", "2026-07-05 18:00", "2026-07-06 06:00")]
    [InlineData("2026-07-06 18:00:00", "2026-07-06 18:00", "2026-07-07 06:00")]
    [InlineData("2026-07-07 02:00:00", "2026-07-06 18:00", "2026-07-07 06:00")]
    [InlineData("2026-07-11 05:00:00", "2026-07-10 18:00", "2026-07-11 06:00")]
    [InlineData("2026-07-11 12:00:00", "2026-07-11 06:00", "2026-07-11 18:00")]
    [InlineData("2026-07-12 20:00:00", "2026-07-12 18:00", "2026-07-13 06:00")]
    public void Should_Return_Containing_Period_When_Off_Hours(string local, string start, string end)
    {
        var period = CreateSchedule("06:00", "18:00").GetOffHoursPeriod(ToUtc(local));

        period.ShouldBe(new OffHoursPeriod(ToUtc(start), ToUtc(end)));
    }

    [Theory]
    [InlineData("2026-07-06 06:00:00")]
    [InlineData("2026-07-06 17:59:59")]
    public void Should_Return_Null_When_Within_Regular_Hours(string local)
    {
        CreateSchedule("06:00", "18:00").GetOffHoursPeriod(ToUtc(local)).ShouldBeNull();
    }

    [Fact]
    public void Should_Follow_Changed_Regular_Hours()
    {
        var instant = ToUtc("2026-07-06 17:30");

        CreateSchedule("06:00", "18:00").GetOffHoursPeriod(instant).ShouldBeNull();
        CreateSchedule("05:00", "17:00").GetOffHoursPeriod(instant).ShouldNotBeNull();
    }

    [Fact]
    public void Should_Use_The_Offset_In_Effect_On_The_Date()
    {
        var schedule = CreateSchedule("06:00", "18:00");

        // 6:00am is 14:00 UTC in January 2025 and 13:00 UTC in July 2025
        schedule.GetOffHoursPeriod(Utc("2025-01-06 13:59")).ShouldNotBeNull();
        schedule.GetOffHoursPeriod(Utc("2025-01-06 14:00")).ShouldBeNull();
        schedule.GetOffHoursPeriod(Utc("2025-07-07 12:59")).ShouldNotBeNull();
        schedule.GetOffHoursPeriod(Utc("2025-07-07 13:00")).ShouldBeNull();
    }

    [Fact]
    public void Should_Not_Go_Back_An_Hour_In_Winter_After_BC_Stopped_Changing_Clocks()
    {
        // 1:20pm in BC on 2026-12-29, which is 12:20pm in the US Pacific zone
        var instant = Utc("2026-12-29 20:20");

        CreateSchedule("06:00", "13:00").GetOffHoursPeriod(instant).ShouldNotBeNull();
        CreateSchedule("06:00", "14:00").GetOffHoursPeriod(instant).ShouldBeNull();
    }

    [Fact]
    public void Should_Handle_A_Boundary_Skipped_By_The_Clock_Change()
    {
        // 2:30am did not exist on 2025-03-09
        var period = CreateSchedule("02:30", "18:00").GetOffHoursPeriod(Utc("2025-03-09 09:00"));

        period!.Value.EndUtc.ShouldBe(Utc("2025-03-09 10:30"));
    }

    [Theory]
    [InlineData("18:00", "06:00")]
    [InlineData("06:00", "06:00")]
    public void Should_Reject_Hours_That_Do_Not_Start_Before_They_End(string start, string end)
    {
        Should.Throw<BusinessException>(() => CreateSchedule(start, end))
            .Code.ShouldBe(GrantManagerDomainErrorCodes.RegularHoursStartMustBeBeforeEnd);
    }

    [Fact]
    public void Should_Reject_A_Schedule_Without_Working_Days()
    {
        Should.Throw<BusinessException>(() => new RegularHoursSchedule(new(6, 0), new(18, 0), [], Vancouver))
            .Code.ShouldBe(GrantManagerDomainErrorCodes.RegularHoursWorkingDayRequired);
    }

    private static RegularHoursSchedule CreateSchedule(string start, string end)
    {
        return new RegularHoursSchedule(
            TimeOnly.Parse(start, CultureInfo.InvariantCulture),
            TimeOnly.Parse(end, CultureInfo.InvariantCulture),
            Weekdays,
            Vancouver);
    }

    private static DateTime ToUtc(string local)
    {
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.Parse(local, CultureInfo.InvariantCulture), Vancouver);
    }

    private static DateTime Utc(string value)
    {
        return DateTime.SpecifyKind(DateTime.Parse(value, CultureInfo.InvariantCulture), DateTimeKind.Utc);
    }
}
