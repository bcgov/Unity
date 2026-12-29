using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using Unity.GrantManager.Settings;
using Unity.Modules.Shared.Utils;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// Reads and validates the global off-hours access settings. Times are in BC Pacific time.
/// </summary>
public class OffHoursAccessSettingsManager(
    ISettingProvider settingProvider,
    ISettingManager settingManager) : DomainService
{
    private const string TimeFormat = "HH:mm";
    private static readonly char[] RecipientSeparators = [';', ',', '\r', '\n'];

    public virtual async Task<OffHoursAccessSettings> GetAsync()
    {
        return new OffHoursAccessSettings(
            await settingProvider.GetAsync<bool>(SettingsConstants.OffHoursAccess.RecordingEnabled),
            CreateSchedule(
                await GetTimeAsync(SettingsConstants.OffHoursAccess.RegularHoursStart),
                await GetTimeAsync(SettingsConstants.OffHoursAccess.RegularHoursEnd),
                (await GetRequiredAsync(SettingsConstants.OffHoursAccess.WorkingDays))
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(Enum.Parse<DayOfWeek>)),
            await settingProvider.GetAsync<bool>(SettingsConstants.OffHoursAccess.WeeklyReportEnabled),
            Enum.Parse<DayOfWeek>(await GetRequiredAsync(SettingsConstants.OffHoursAccess.ReportDay)),
            await GetTimeAsync(SettingsConstants.OffHoursAccess.ReportTime),
            ParseRecipients(await GetRequiredAsync(SettingsConstants.OffHoursAccess.ReportRecipients)));
    }

    public virtual async Task UpdateAsync(OffHoursAccessSettings settings)
    {
        var current = await GetAsync();
        if (settings.ReportDay != current.ReportDay || settings.ReportTime != current.ReportTime)
        {
            await SetUtcAsync(SettingsConstants.OffHoursAccess.ReportScheduleChangedAt, Clock.Now.ToUniversalTime());
        }

        await SetAsync(SettingsConstants.OffHoursAccess.RecordingEnabled, settings.RecordingEnabled.ToString());
        await SetAsync(SettingsConstants.OffHoursAccess.RegularHoursStart, FormatTime(settings.RegularHours.Start));
        await SetAsync(SettingsConstants.OffHoursAccess.RegularHoursEnd, FormatTime(settings.RegularHours.End));
        await SetAsync(SettingsConstants.OffHoursAccess.WorkingDays, string.Join(",", settings.RegularHours.WorkingDays));
        await SetAsync(SettingsConstants.OffHoursAccess.WeeklyReportEnabled, settings.WeeklyReportEnabled.ToString());
        await SetAsync(SettingsConstants.OffHoursAccess.ReportDay, settings.ReportDay.ToString());
        await SetAsync(SettingsConstants.OffHoursAccess.ReportTime, FormatTime(settings.ReportTime));
        await SetAsync(SettingsConstants.OffHoursAccess.ReportRecipients, string.Join(";", settings.ReportRecipients));
    }

    /// <summary>
    /// The end of the time already covered by weekly reports, or null before the first one is scheduled.
    /// </summary>
    public virtual Task<DateTime?> FindReportedUntilAsync()
    {
        return FindUtcAsync(SettingsConstants.OffHoursAccess.ReportedUntil);
    }

    /// <summary>
    /// When the report day or time was last changed, or null if it never was.
    /// </summary>
    public virtual Task<DateTime?> FindReportScheduleChangedAtAsync()
    {
        return FindUtcAsync(SettingsConstants.OffHoursAccess.ReportScheduleChangedAt);
    }

    public virtual Task SetReportedUntilAsync(DateTime utcTime)
    {
        return SetUtcAsync(SettingsConstants.OffHoursAccess.ReportedUntil, utcTime);
    }

    public static RegularHoursSchedule CreateSchedule(TimeOnly start, TimeOnly end, IEnumerable<DayOfWeek> workingDays)
    {
        return new RegularHoursSchedule(start, end, workingDays, DateTimeExtensions.PacificTimeZone);
    }

    /// <summary>
    /// Splits a list of email addresses separated by semicolons, commas or new lines, rejecting invalid ones.
    /// </summary>
    public static IReadOnlyList<string> ParseRecipients(string? recipients)
    {
        var addresses = (recipients ?? string.Empty)
            .Split(RecipientSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (addresses.Length == 0)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.OffHoursReportRecipientRequired);
        }

        var invalid = Array.Find(addresses, address =>
            !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address);
        if (invalid != null)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.OffHoursReportRecipientInvalid)
                .WithData("address", invalid);
        }

        return addresses;
    }

    private Task SetAsync(string name, string value) => settingManager.SetGlobalAsync(name, value);

    private Task SetUtcAsync(string name, DateTime utcTime)
    {
        return SetAsync(name, utcTime.ToString("O", CultureInfo.InvariantCulture));
    }

    private async Task<DateTime?> FindUtcAsync(string name)
    {
        var value = await settingProvider.GetOrNullAsync(name);
        return string.IsNullOrEmpty(value)
            ? null
            : DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    private async Task<TimeOnly> GetTimeAsync(string name)
    {
        return TimeOnly.ParseExact(await GetRequiredAsync(name), TimeFormat, CultureInfo.InvariantCulture);
    }

    private async Task<string> GetRequiredAsync(string name)
    {
        return await settingProvider.GetOrNullAsync(name)
            ?? throw new AbpException($"Setting '{name}' has no value.");
    }

    private static string FormatTime(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);
}
