using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Unity.GrantManager.AccessLogs;
using Volo.Abp;
using Volo.Abp.Settings;

namespace Unity.GrantManager.Web.Pages.Settings.UnityAdmin;

public class OffHoursAccessInput
{
    public bool RecordingEnabled { get; set; }
    public TimeOnly RegularHoursStart { get; set; }
    public TimeOnly RegularHoursEnd { get; set; }
    public List<DayOfWeek> WorkingDays { get; set; } = [];
    public bool WeeklyReportEnabled { get; set; }
    public DayOfWeek ReportDay { get; set; }
    public TimeOnly ReportTime { get; set; }
    public string? ReportRecipients { get; set; }
}

public partial class IndexModel
{
    public OffHoursAccessInput OffHoursAccess { get; set; } = new();

    /// <summary>
    /// Opens the off-hours section after its form is submitted.
    /// </summary>
    public bool ShowOffHoursAccessSection { get; set; }

    [TempData]
    public string? OffHoursAccessMessage { get; set; }

    [TempData]
    public string? OffHoursAccessError { get; set; }

    private async Task LoadOffHoursAccessSettingsAsync(OffHoursAccessSettingsManager settingsManager)
    {
        ShowOffHoursAccessSection = OffHoursAccessMessage != null || OffHoursAccessError != null;
        var settings = await settingsManager.GetAsync();
        OffHoursAccess = new OffHoursAccessInput
        {
            RecordingEnabled = settings.RecordingEnabled,
            RegularHoursStart = settings.RegularHours.Start,
            RegularHoursEnd = settings.RegularHours.End,
            WorkingDays = settings.RegularHours.WorkingDays.ToList(),
            WeeklyReportEnabled = settings.WeeklyReportEnabled,
            ReportDay = settings.ReportDay,
            ReportTime = settings.ReportTime,
            ReportRecipients = string.Join("; ", settings.ReportRecipients)
        };
    }

    public async Task<IActionResult> OnPostOffHoursAccessAsync(
        [Bind(Prefix = nameof(OffHoursAccess))] OffHoursAccessInput input,
        [FromServices] OffHoursAccessSettingsManager settingsManager,
        [FromServices] ISettingProvider settingProvider)
    {
        if (!ModelState.IsValid)
        {
            ModelState.AddModelError(string.Empty, L["OffHoursAccess:InvalidInput"]);
        }
        else
        {
            try
            {
                await settingsManager.UpdateAsync(new OffHoursAccessSettings(
                    input.RecordingEnabled,
                    OffHoursAccessSettingsManager.CreateSchedule(
                        input.RegularHoursStart, input.RegularHoursEnd, input.WorkingDays),
                    input.WeeklyReportEnabled,
                    input.ReportDay,
                    input.ReportTime,
                    OffHoursAccessSettingsManager.ParseRecipients(input.ReportRecipients)));

                OffHoursAccessMessage = L["OffHoursAccess:Saved"];
                return RedirectToPage();
            }
            catch (BusinessException ex) when (ex.Code != null)
            {
                var message = ex.Data.Keys.Cast<string>().Aggregate(
                    L[ex.Code].Value,
                    (text, key) => text.Replace($"{{{key}}}", ex.Data[key]?.ToString()));
                ModelState.AddModelError(string.Empty, message);
            }
        }

        await LoadAdminPageStateAsync();
        await LoadRetentionSettingsAsync(settingProvider);
        OffHoursAccess = input;
        ShowOffHoursAccessSection = true;
        return Page();
    }

    public async Task<IActionResult> OnPostOffHoursTestReportAsync(
        [FromServices] IOffHoursAccessReportAppService reportAppService)
    {
        try
        {
            await reportAppService.SendTestAsync();
            OffHoursAccessMessage = L["OffHoursAccess:TestReportSent"];
        }
        catch (BusinessException ex) when (ex.Code != null)
        {
            OffHoursAccessError = L[ex.Code];
        }

        return RedirectToPage();
    }
}
