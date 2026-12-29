using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Quartz;
using Unity.Modules.Shared.Utils;

namespace Unity.GrantManager.AccessLogs.BackgroundWorkers;

/// <summary>
/// Checks every 15 minutes whether the weekly report is due, so that a changed schedule applies without a restart.
/// </summary>
[DisallowConcurrentExecution]
public class OffHoursAccessReportWorker : UnityQuartzBackgroundWorkerBase
{
    private readonly OffHoursAccessReportService _reportService;

    public OffHoursAccessReportWorker(OffHoursAccessReportService reportService)
    {
        _reportService = reportService;

        JobDetail = JobBuilder
            .Create<OffHoursAccessReportWorker>()
            .WithIdentity(nameof(OffHoursAccessReportWorker))
            .Build();

        // Two minutes past, so that activity up to the report time has been saved
        Trigger = TriggerBuilder
            .Create()
            .WithIdentity(nameof(OffHoursAccessReportWorker))
            .WithSchedule(CronScheduleBuilder.CronSchedule("0 2/15 * * * ?")
                .WithMisfireHandlingInstructionDoNothing())
            .Build();
    }

    protected override async Task ExecuteInBackgroundAsync(IJobExecutionContext context)
    {
        try
        {
            await _reportService.SendIfDueAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error in {Worker}", nameof(OffHoursAccessReportWorker));
        }
    }
}
