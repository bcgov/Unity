using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Unity.Modules.Shared.Utils;
public static class DateTimeExtensions
{
    // BC Pacific timezone: PST/PDT depending on time of year.
    // BC stays on UTC-7 all year from 2026. On Windows, .NET maps "America/Vancouver" to the US Pacific zone,
    // which still changes its clocks, so the BC zone must be requested by its Windows name.
    private const string WindowsPacificId = "British Columbia Standard Time";
    private const string IanaPacificId = "America/Vancouver";
    private static readonly Lazy<TimeZoneInfo> VancouverTimeZone = new(GetPacificTimeZone, isThreadSafe: true);

    // BC Mountain timezone: Peace River / NE BC region — MST/MDT, DST still applies.
    private const string WindowsMountainId = "Mountain Standard Time";
    private const string IanaMountainId = "America/Edmonton";
    private static readonly Lazy<TimeZoneInfo> MountainTimeZone = new(GetMountainTimeZone, isThreadSafe: true);

    /// <summary>
    /// The time zone used for BC Pacific time.
    /// </summary>
    public static TimeZoneInfo PacificTimeZone => VancouverTimeZone.Value;

    /// <summary>
    /// Formats a nullable <see cref="DateTime"/> value as an ISO 8601-compliant UTC timestamp.
    /// </summary>
    public static string FormatTimestamp(DateTime? utcTime)
    {
        if (!utcTime.HasValue)
            return string.Empty;

        var utcTimeValue = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);

        return utcTimeValue.ToString("o", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a given UTC time to BC Pacific Time and formats it as a string.
    /// Added support for historic PST rendering.
    /// </summary>
    /// <param name="utcTime">The UTC time to convert. If <see langword="null"/>, an empty string is returned.</param>
    /// <returns>A string formatted as "yyyy-MM-dd h:mm tt (PST)" or "yyyy-MM-dd h:mm tt (PDT)".</returns>
    public static string FormatPacificTime(DateTime? utcTime)
    {
        if (!utcTime.HasValue)
            return string.Empty;

        var utcTimeValue = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);

        var pacificTz = VancouverTimeZone.Value;
        var ptDateTime = TimeZoneInfo.ConvertTimeFromUtc(utcTimeValue, pacificTz);
        string abbr = "(PCT)";

        return $"{ptDateTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture)} {abbr}";
    }

    /// <summary>
    /// Converts a given UTC time to BC Mountain Time (Peace River / NE BC region) and formats it.
    /// Unlike BC's Pacific zone, the Mountain timezone in BC DOES observe Daylight Saving Time in 2026:
    /// MST (UTC-7) in winter, MDT (UTC-6) in summer.
    /// </summary>
    /// <param name="utcTime">The UTC time to convert. If <see langword="null"/>, an empty string is returned.</param>
    /// <returns>A string formatted as "yyyy-MM-dd h:mm tt (MST)" or "yyyy-MM-dd h:mm tt (MDT)".</returns>
    public static string FormatMountainTime(DateTime? utcTime)
    {
        if (!utcTime.HasValue)
            return string.Empty;

        var utcTimeValue = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);

        var mountainTz = MountainTimeZone.Value;
        var mtDateTime = TimeZoneInfo.ConvertTimeFromUtc(utcTimeValue, mountainTz);
        string abbr = mountainTz.IsDaylightSavingTime(mtDateTime) ? "(MDT)" : "(MST)";

        return $"{mtDateTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture)} {abbr}";
    }

    private static TimeZoneInfo GetPacificTimeZone()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            if (TryFindTimeZone(WindowsPacificId, out var tz)) return tz;
            if (TryFindTimeZone(IanaPacificId, out tz)) return tz;
        }
        else
        {
            if (TryFindTimeZone(IanaPacificId, out var tz)) return tz;
            if (TryFindTimeZone(WindowsPacificId, out tz)) return tz;
        }

        throw new TimeZoneNotFoundException(
            $"Neither '{WindowsPacificId}' nor '{IanaPacificId}' time zone IDs were found on this system.");
    }

    private static TimeZoneInfo GetMountainTimeZone()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            if (TryFindTimeZone(WindowsMountainId, out var tz)) return tz;
            if (TryFindTimeZone(IanaMountainId, out tz)) return tz;
        }
        else
        {
            if (TryFindTimeZone(IanaMountainId, out var tz)) return tz;
            if (TryFindTimeZone(WindowsMountainId, out tz)) return tz;
        }

        throw new TimeZoneNotFoundException(
            $"Neither '{WindowsMountainId}' nor '{IanaMountainId}' time zone IDs were found on this system.");
    }

    private static bool TryFindTimeZone(string id, out TimeZoneInfo tz)
    {
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException) {
            tz = null!;
            return false;
        }
        catch (InvalidTimeZoneException) {
            tz = null!;
            return false;
        }
    }
}
