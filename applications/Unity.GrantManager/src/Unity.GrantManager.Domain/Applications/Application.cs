using System;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using Unity.GrantManager.Assessments;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Identity;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Unity.GrantManager.Applications;

// NOTE: See https://learn.microsoft.com/en-us/ef/core/miscellaneous/nullable-reference-types#required-navigation-properties

public class Application : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid ApplicationFormId { get; set; }

    public virtual ApplicationForm ApplicationForm
    {
        set => _applicationForm = value;
        get => _applicationForm
            ?? throw new InvalidOperationException("Uninitialized property: " + nameof(ApplicationForm));
    }

    private ApplicationForm? _applicationForm;

    public Guid ApplicantId { get; set; }

    public virtual Applicant Applicant
    {
        set => _applicant = value;
        get => _applicant
               ?? throw new InvalidOperationException("Uninitialized property: " + nameof(Applicant));
    }

    private Applicant? _applicant;

    public virtual ApplicantAgent? ApplicantAgent { get; set; }

    public Collection<ApplicationContact> ApplicationContacts { get; set; } = [];

    /// <summary>Contact 2 from the loaded application contacts.</summary>
    [NotMapped]
    public ApplicationContact? Contact2Info =>
        ApplicationContacts.FirstOrDefault(contact => contact.ContactType == ApplicationContactOptionList.Contact2);

    public Guid ApplicationStatusId { get; set; }

    public virtual ApplicationStatus ApplicationStatus
    {
        set => _applicationStatus = value;
        get => _applicationStatus
               ?? throw new InvalidOperationException("Uninitialized property: " + nameof(ApplicationStatus));
    }
    private ApplicationStatus? _applicationStatus;

    public virtual Collection<Assessment>? Assessments { get; set; }
    public virtual Collection<ApplicationTags>? ApplicationTags { get; set; }
    public virtual Collection<ApplicationAssignment>? ApplicationAssignments { get; set; }
    public virtual Collection<ApplicationLink>? ApplicationLinks { get; set; }

    public string ProjectName { get; set; } = string.Empty;
    public string ReferenceNo { get; set; } = string.Empty;
    public decimal RequestedAmount { get; set; }
    public decimal TotalProjectBudget { get; set; }
    public string? EconomicRegion { get; set; } = null;
    public string? City { get; set; } = null;
    public DateTime? ProposalDate { get; set; }
    public DateTime SubmissionDate { get; set; }
    public DateTime? AssessmentStartDate { get; set; }
    public DateTime? FinalDecisionDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? NotificationDate { get; set; }

    [Column(TypeName = "jsonb")]
    public string? Payload { get; set; }

    public string? ProjectSummary { get; set; }

    public int? TotalScore { get; set; } = null;

    public decimal RecommendedAmount { get; set; } = 0;

    public decimal ApprovedAmount { get; set; } = 0;

    public string? LikelihoodOfFunding { get; set; }

    public string? DueDiligenceStatus { get; set; }

    public string? SubStatus { get; set; }

    public bool ExternalStatusVisibility { get; set; } = false;

    public string? DeclineRational { get; set; }

    public string? Notes { get; set; }

    public string? AssessmentResultStatus { get; set; }

    public DateTime? AssessmentResultDate { get; set; }

    public DateTime? ProjectStartDate { get; set; }

    public DateTime? ProjectEndDate { get; set; }

    public double? PercentageTotalProjectBudget { get; set; }

    public decimal? ProjectFundingTotal { get; set; }

    public string? Community { get; set; }

    public int? CommunityPopulation { get; set; }

    public string? Acquisition { get; set; }

    public string? Forestry { get; set; }

    public string? ForestryFocus { get; set; }

    // This is the Project Level Electoral District, not the Applicant's Electoral District.
    public string? ElectoralDistrict { get; set; }

    // This is the Applicant's Electoral District, relevant to either the Applicants Physical or Mailing address.
    public string? ApplicantElectoralDistrict { get; set; }

    public string? Place { get; set; }

    public string? RegionalDistrict { get; set; }

    public Guid? TenantId { get; set; }

    public Guid? DefaultSiteId { get; set; }

    public Guid? OwnerId { get; set; }
    // Navigation Property - Application Status
    public virtual Person? Owner { get; set; }
    public string? ContractNumber { get; set; }
    public DateTime? ContractExecutionDate { get; set; }
    public string? RiskRanking { get; set; }
    public virtual Collection<ApplicantAddress>? ApplicantAddresses { get; set; }
    public string? UnityApplicationId { get; set; }

    public string? AIAnalysis { get; set; }

    public bool EligibleForRenewal { get; set; }

    public bool IsInFinalDecisionState()
    {
        return GrantApplicationStateGroups.FinalDecisionStates.Contains(ApplicationStatus.StatusCode);
    }

    public void UpdateAlwaysChangeableFields(string? notes, string? subStatus, string? likelihoodOfFunding, decimal? totalProjectBudget, DateTime? notificationDate, string? riskRanking)
    {
        Notes = notes;
        SubStatus = subStatus;
        LikelihoodOfFunding = likelihoodOfFunding;
        TotalProjectBudget = totalProjectBudget ?? 0;
        NotificationDate = notificationDate;
        RiskRanking = riskRanking;

        // Recalculate percentage when TotalProjectBudget changes
        UpdatePercentageTotalProjectBudget();
    }

    public void UpdateApprovalFieldsRequiringPostEditPermission(decimal? approvedAmount)
    {
        ApprovedAmount = approvedAmount ?? 0;
    }

    public void UpdateAssessmentResultFieldsRequiringPostEditPermission(decimal? requestedAmount, int? totalScore)
    {
        RequestedAmount = requestedAmount ?? 0;
        TotalScore = totalScore ?? 0;

        // Recalculate percentage when RequestedAmount changes
        UpdatePercentageTotalProjectBudget();
    }

    public void UpdateAssessmentResultStatus(string? assessmentResultStatus)
    {
        if (assessmentResultStatus != AssessmentResultStatus)
        {
            AssessmentResultDate = DateTime.UtcNow;
        }

        AssessmentResultStatus = assessmentResultStatus;
    }

    public void UpdateFieldsOnlyForPreFinalDecision(string? dueDiligenceStatus, decimal? recommendedAmount, string? declineRational)
    {
        DueDiligenceStatus = dueDiligenceStatus;
        RecommendedAmount = recommendedAmount ?? 0;
        DeclineRational = declineRational;
    }

    public void SetDeclineRational(string? declineRational)
    {
        DeclineRational = declineRational;
    }

    public void UpdateEligibleForRenewal(bool eligibleForRenewal)
    {
        EligibleForRenewal = eligibleForRenewal;
    }

    /// <summary>
    /// Validates and sets the DueDate property.
    /// </summary>
    /// <param name="dueDate"></param>
    /// <exception cref="BusinessException"></exception>
    public void ValidateAndSetDueDate(DateTime? dueDate)
    {
        if ((DueDate != dueDate) && dueDate != null && dueDate.Value < DateTime.Now.AddDays(-1))
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.DueDateInPast);
        }
        else
        {
            DueDate = dueDate;
        }
    }

    /// <summary>
    /// Validates and sets the FinalDecisionDate property.
    /// </summary>
    /// <param name="finalDecisionDate"></param>
    /// <exception cref="BusinessException"></exception>
    public void ValidateAndSetFinalDecisionDate(DateTime? finalDecisionDate)
    {
        if ((FinalDecisionDate != finalDecisionDate) && finalDecisionDate != null && finalDecisionDate.Value > DateTime.Now)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.DecisionDateInFuture);
        }
        else
        {
            FinalDecisionDate = finalDecisionDate;
        }
    }

    /// <summary>
    /// Validates and sets the ApprovedAmount property.
    /// </summary>
    /// <param name="approvedAmount"></param>
    /// <exception cref="BusinessException"></exception>
    public void ValidateAndSetApprovedAmount(decimal approvedAmount)
    {
        if ((ApprovedAmount != approvedAmount) && approvedAmount <= 0m)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.ApprovedAmountRequired);
        }
        else
        {
            ApprovedAmount = approvedAmount;
        }
    }

    /// <summary>
    /// Validates the recommended amount for direct approval.
    /// </summary>
    /// <param name="recommendedAmount"></param>
    /// <param name="isDirectApproval"></param>
    /// <exception cref="BusinessException"></exception>
    public void ValidateDirectApprovalRecommendedAmount(decimal recommendedAmount, bool? isDirectApproval)
    {
        if (isDirectApproval != true && (RecommendedAmount != recommendedAmount) && recommendedAmount <= 0m)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.RecommendedAmountRequired);
        }
    }

    /// <summary>
    /// Calculates and updates the PercentageTotalProjectBudget property based on
    /// RequestedAmount and TotalProjectBudget values.
    /// This method should be called whenever either of those properties change.
    /// </summary>
    public void UpdatePercentageTotalProjectBudget()
    {
        PercentageTotalProjectBudget
            = (this.TotalProjectBudget == 0)
            ? 0 : decimal.Multiply(decimal.Divide(this.RequestedAmount, this.TotalProjectBudget), 100).To<double>();
    }
}

