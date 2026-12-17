using System;
using System.Collections.Generic;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

public class ProjectInfoWorksheetBackfillResultDto
{
    /// <summary>Plain-language summary of the run. Read this first.</summary>
    public List<string> Summary { get; set; } = [];

    /// <summary>What to do about each issue found, with the list in this report that names the affected records.</summary>
    public List<string> NextSteps { get; set; } = [];

    public Guid TenantId { get; set; }
    public bool DryRun { get; set; }

    /// <summary>Set when the tenant was not processed (e.g. the Unity.Flex feature is off).</summary>
    public string? SkippedReason { get; set; }

    /// <summary>Applications with at least one non-empty core value.</summary>
    public int ApplicationsScanned { get; set; }

    /// <summary>Applications that had (or, in a dry run, would have) at least one value written.</summary>
    public int ApplicationsMigrated { get; set; }

    /// <summary>Applications where every core value already had a worksheet value.</summary>
    public int ApplicationsAlreadyPopulated { get; set; }

    /// <summary>Values written (or that would be written), keyed by worksheet field key.</summary>
    public Dictionary<string, int> FieldsMigrated { get; set; } = [];

    /// <summary>Values skipped because the worksheet already had a value, keyed by worksheet field key.</summary>
    public Dictionary<string, int> FieldsAlreadyPopulated { get; set; } = [];

    /// <summary>Applications with no submission or no resolvable form version.</summary>
    public List<Guid> ApplicationsWithoutFormVersion { get; set; } = [];

    /// <summary>
    /// Form versions that have candidate applications but no "Project Info" worksheet linked to the
    /// Project Info tab: the BA must link the worksheet to these and the backfill must be rerun.
    /// </summary>
    public List<FormVersionWithoutWorksheetDto> FormVersionsWithoutWorksheet { get; set; } = [];

    /// <summary>Core values that match none of the worksheet field's options; review and fix by hand.</summary>
    public List<UnmappedValueDto> UnmappedValues { get; set; } = [];

    /// <summary>Applications whose write failed; the rest of the batch is still processed.</summary>
    public List<FailedApplicationDto> Failures { get; set; } = [];
}

public class FormVersionWithoutWorksheetDto
{
    public Guid FormVersionId { get; set; }
    public int ApplicationCount { get; set; }
}

public class UnmappedValueDto
{
    public Guid ApplicationId { get; set; }
    public string FieldKey { get; set; } = string.Empty;
    public string CoreValue { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public class FailedApplicationDto
{
    public Guid ApplicationId { get; set; }
    public string Error { get; set; } = string.Empty;
}
