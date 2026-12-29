using System;
using Volo.Abp.Application.Dtos;

namespace Unity.GrantManager.AccessLogs;

public class GetOffHoursAccessLogsInput : PagedAndSortedResultRequestDto
{
    /// <summary>
    /// The first day to include, in BC Pacific time.
    /// </summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>
    /// The last day to include, in BC Pacific time.
    /// </summary>
    public DateOnly? ToDate { get; set; }

    /// <summary>
    /// Part of a user or tenant name.
    /// </summary>
    public string? Filter { get; set; }
}
