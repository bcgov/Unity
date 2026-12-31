using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.Data;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// Moves off-hours activity from memory to the database.
/// </summary>
public class OffHoursAccessLogManager(
    OffHoursActivityBuffer buffer,
    OffHoursAccessSettingsManager settingsManager,
    IOffHoursAccessLogRepository repository,
    IUnitOfWorkManager unitOfWorkManager,
    IDataFilter dataFilter) : DomainService
{
    /// <summary>
    /// Applies the current settings to activity collected from now on.
    /// </summary>
    public virtual async Task RefreshScheduleAsync()
    {
        var settings = await settingsManager.GetAsync();
        buffer.SetSchedule(settings.RecordingEnabled ? settings.RegularHours : null);
    }

    /// <summary>
    /// Saves everything collected so far. Activity that cannot be saved is kept for the next attempt.
    /// </summary>
    public virtual async Task SaveCollectedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var activity in buffer.TakeAll())
        {
            try
            {
                await SaveWithRetryAsync(activity, cancellationToken);
            }
            catch (Exception ex)
            {
                buffer.Add(activity);
                Logger.LogWarning(ex, "Off-hours activity of user {UserId} could not be saved and will be retried.", activity.UserId);
            }
        }
    }

    private async Task SaveWithRetryAsync(OffHoursActivity activity, CancellationToken cancellationToken)
    {
        try
        {
            await SaveAsync(activity, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Another web server may have just created the same record, in which case it can now be updated
            Logger.LogDebug(ex, "Retrying to save off-hours activity of user {UserId}.", activity.UserId);
            await SaveAsync(activity, cancellationToken);
        }
    }

    private async Task SaveAsync(OffHoursActivity activity, CancellationToken cancellationToken)
    {
        // Runs for the host, while the records belong to different tenants
        using (dataFilter.Disable<IMultiTenant>())
        using (var unitOfWork = unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            if (!await repository.TryAddToExistingAsync(activity, cancellationToken))
            {
                await repository.InsertAsync(
                    new OffHoursAccessLog(GuidGenerator.Create(), activity), cancellationToken: cancellationToken);
            }

            await unitOfWork.CompleteAsync(cancellationToken);
        }
    }
}
