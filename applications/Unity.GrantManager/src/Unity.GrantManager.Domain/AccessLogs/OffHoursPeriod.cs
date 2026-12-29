using System;

namespace Unity.GrantManager.AccessLogs;

/// <summary>
/// A continuous block of off-hours time. The start is inclusive and the end is exclusive.
/// </summary>
public readonly record struct OffHoursPeriod(DateTime StartUtc, DateTime EndUtc);
