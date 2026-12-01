using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.AI.Generation;
using Unity.AI.Models;
using Unity.AI.Responses;
using Unity.AI.Settings;
using Unity.Flex.WorksheetInstances;
using Unity.Flex.Worksheets;
using Unity.GrantManager.ApplicantProfile;
using Unity.GrantManager.Applicants;
using Unity.GrantManager.ApplicationForms;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Events;
using Unity.GrantManager.Flex;
using Unity.GrantManager.GlobalTag;
using Unity.GrantManager.Identity;
using Unity.GrantManager.Payments;
using Unity.GrantManager.Permissions;
using Unity.Modules.Shared;
using Unity.Modules.Shared.Correlation;
using Unity.Modules.Shared.Specializations;
using Unity.Payments.PaymentRequests;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Uow;

namespace Unity.GrantManager.GrantApplications;

// Suppress S107: Methods should not have too many parameters
#pragma warning disable S107 // Methods should not have too many parameters
[Authorize]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(GrantApplicationAppService), typeof(IGrantApplicationAppService))]
public class GrantApplicationAppService(
    IApplicationManager applicationManager,
    IApplicationRepository applicationRepository,
    IApplicationStatusRepository applicationStatusRepository,
    IApplicationFormSubmissionRepository applicationFormSubmissionRepository,
    IApplicantRepository applicantRepository,
    IApplicationFormRepository applicationFormRepository,
    IRepository<ApplicationContact, Guid> applicationContactRepository,
    IApplicantAddressRepository applicantAddressRepository,
    IApplicantSupplierAppService applicantSupplierService,
    IPaymentRequestAppService paymentRequestService,
    IFeatureChecker featureChecker,
    AIFeatureGuard aiFeatureGuard,
    IUnitOfWorkManager unitOfWorkManager)
    : GrantManagerAppService, IGrantApplicationAppService
#pragma warning restore S107 // Methods should not have too many parameters
{
    private static readonly JsonSerializerOptions AiAnalysisReadOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions AiAnalysisWriteOptions = new()
    {
        WriteIndented = true
    };

    private async Task EnsureAiOperationAccessAsync(string operationType, bool requiresGeneratePermission)
    {
        var operation = AIGenerationOperations.Get(operationType);
        await aiFeatureGuard.EnsureEnabledAsync(operation.FeatureName, operation.DisabledErrorCode);
        await CheckPolicyAsync(requiresGeneratePermission ? operation.GeneratePermission : operation.ViewPermission);
    }

    private async Task<bool> CanAccessAiOperationAsync(string operationType, bool requiresGeneratePermission)
    {
        var operation = AIGenerationOperations.Get(operationType);
        if (!await featureChecker.IsEnabledAsync(operation.FeatureName))
        {
            return false;
        }

        var permission = requiresGeneratePermission ? operation.GeneratePermission : operation.ViewPermission;
        return await AuthorizationService.IsGrantedAsync(permission);
    }

    public async Task<PagedResultDto<GrantApplicationDto>> GetListAsync(GrantApplicationListInputDto input)
    {
        var listRecords = await applicationRepository.GetApplicationListRecordsAsync(
            input.SkipCount,
            input.MaxResultCount,
            input.Sorting,
            input.SubmittedFromDate,
            input.SubmittedToDate,
            requestedFields: input.RequestedFields
        );

        var applicationIds = listRecords.Select(r => r.Id).ToList();


        // Fetch payment rollup batch only when the feature is enabled AND at least one
        // payment column is visible. The two payment column sNames are "totalPaidAmount"
        // and "paymentInfo"; null RequestedFields means all columns are requested.
        bool paymentColumnsRequested = input.RequestedFields == null || input.RequestedFields.Any(f =>
                f.Equals("totalPaidAmount", StringComparison.OrdinalIgnoreCase)
             || f.Equals("paymentInfo", StringComparison.OrdinalIgnoreCase));


        bool paymentsFeatureEnabled = false;
        if (paymentColumnsRequested) // Only even check if a column is requested.
        {
            paymentsFeatureEnabled = await FeatureChecker.IsEnabledAsync(PaymentConsts.UnityPaymentsFeature);
        }

        Dictionary<Guid, ApplicationPaymentRollupDto> paymentRollupBatch = [];

        if (paymentColumnsRequested && paymentsFeatureEnabled && applicationIds.Count > 0)
        {
            paymentRollupBatch = await paymentRequestService.GetApplicationPaymentRollupBatchAsync(applicationIds);
        }

        var appDtos = listRecords.Select(rec =>
        {
            var appDto = new GrantApplicationDto
            {
                Id = rec.Id,
                ProjectName = rec.ProjectName,
                ReferenceNo = rec.ReferenceNo,
                RequestedAmount = rec.RequestedAmount,
                TotalProjectBudget = rec.TotalProjectBudget,
                EconomicRegion = rec.EconomicRegion ?? string.Empty,
                City = rec.City ?? string.Empty,
                ProposalDate = rec.ProposalDate,
                SubmissionDate = rec.SubmissionDate,
                FinalDecisionDate = rec.FinalDecisionDate,
                DueDate = rec.DueDate,
                NotificationDate = rec.NotificationDate,
                ProjectSummary = rec.ProjectSummary ?? string.Empty,
                TotalScore = rec.TotalScore ?? 0,
                RecommendedAmount = rec.RecommendedAmount,
                ApprovedAmount = rec.ApprovedAmount,
                LikelihoodOfFunding = rec.LikelihoodOfFunding ?? string.Empty,
                DueDiligenceStatus = rec.DueDiligenceStatus ?? string.Empty,
                SubStatus = rec.SubStatus ?? string.Empty,
                SubStatusDisplayValue = MapSubstatusDisplayValue(rec.SubStatus ?? string.Empty),
                DeclineRational = MapDeclineRationalDisplayValue(rec.DeclineRational ?? string.Empty),
                Notes = rec.Notes ?? string.Empty,
                AssessmentResultStatus = rec.AssessmentResultStatus ?? string.Empty,
                AssessmentResultDate = rec.AssessmentResultDate,
                ProjectStartDate = rec.ProjectStartDate,
                ProjectEndDate = rec.ProjectEndDate,
                PercentageTotalProjectBudget = rec.PercentageTotalProjectBudget,
                ProjectFundingTotal = rec.ProjectFundingTotal,
                Community = rec.Community,
                CommunityPopulation = rec.CommunityPopulation,
                Acquisition = rec.Acquisition,
                Forestry = rec.Forestry,
                ForestryFocus = rec.ForestryFocus,
                ElectoralDistrict = rec.ElectoralDistrict,
                ApplicantElectoralDistrict = rec.ApplicantElectoralDistrict,
                Place = rec.Place,
                RegionalDistrict = rec.RegionalDistrict,
                OwnerId = rec.OwnerId,
                DefaultSiteId = rec.DefaultSiteId,
                Contact2Type = ApplicantContactRoleOptions.GetLabel(rec.Contact2Type),
                Contact2Name = rec.Contact2Name,
                Contact2Title = rec.Contact2Title,
                Contact2Email = rec.Contact2Email,
                Contact2BusinessPhone = rec.Contact2BusinessPhone,
                Contact2CellPhone = rec.Contact2CellPhone,
                ContractNumber = rec.ContractNumber,
                ContractExecutionDate = rec.ContractExecutionDate,
                RiskRanking = rec.RiskRanking,
                UnityApplicationId = rec.UnityApplicationId,
                ExternalStatusVisibility = rec.ExternalStatusVisibility,
                
                // From ApplicationStatus
                Status = rec.Status,
                ExternalStatus = rec.ExternalStatus,
                PublishedStatus = rec.PublishedStatus,

                // From ApplicationForm
                Category = rec.Category,

                // From Applicant - both the nested DTO and the flattened top-level properties
                Applicant = new GrantApplicationApplicantDto
                {
                    Id = rec.ApplicantId,
                    ApplicantName = rec.ApplicantName ?? string.Empty,
                    SupplierId = rec.ApplicantSupplierId ?? Guid.Empty,
                    Sector = rec.ApplicantSector ?? string.Empty,
                    SubSector = rec.ApplicantSubSector ?? string.Empty,
                    OrgNumber = rec.ApplicantOrgNumber ?? string.Empty,
                    OrgName = rec.ApplicantOrgName ?? string.Empty,
                    OrgStatus = rec.ApplicantOrgStatus ?? string.Empty,
                    BusinessNumber = rec.ApplicantBusinessNumber ?? string.Empty,
                    OrganizationType = rec.ApplicantOrganizationType ?? string.Empty,
                    ApproxNumberOfEmployees = rec.ApplicantApproxNumberOfEmployees ?? string.Empty,
                    SectorSubSectorIndustryDesc = rec.ApplicantSectorSubSectorIndustryDesc ?? string.Empty,
                    RedStop = rec.ApplicantRedStop ?? false,
                    IndigenousOrgInd = rec.ApplicantIndigenousOrgInd ?? string.Empty,
                    UnityApplicantId = rec.ApplicantUnityApplicantId ?? string.Empty,
                    FiscalDay = rec.ApplicantFiscalDay?.ToString() ?? string.Empty,
                    FiscalMonth = rec.ApplicantFiscalMonth ?? string.Empty,
                    FiscalYearEnd = rec.ApplicantFiscalYearEnd
                },
                OrganizationName = rec.ApplicantOrgName ?? string.Empty,
                NonRegOrgName = rec.ApplicantNonRegOrgName ?? string.Empty,
                OrganizationType = rec.ApplicantOrganizationType ?? string.Empty,
                OrgStatus = rec.ApplicantOrgStatus,
                BusinessNumber = rec.ApplicantBusinessNumber,
                OrgNumber = rec.ApplicantOrgNumber,
                ApproxNumberOfEmployees = rec.ApplicantApproxNumberOfEmployees,
                SectorSubSectorIndustryDesc = rec.ApplicantSectorSubSectorIndustryDesc,
                Sector = rec.ApplicantSector,
                SubSector = rec.ApplicantSubSector,

                // From ApplicationContact (Contact Information)
                ContactType = ApplicantContactRoleOptions.GetLabel(rec.ContactType),
                ContactName = rec.ContactName,
                ContactTitle = rec.ContactTitle,
                ContactEmail = rec.ContactEmail,
                ContactBusinessPhone = rec.ContactBusinessPhone,
                ContactCellPhone = rec.ContactCellPhone,

                // From Owner
                Owner = rec.OwnerPersonId.HasValue
                    ? new GrantApplicationAssigneeDto { Id = rec.OwnerPersonId.Value, FullName = rec.OwnerFullName ?? string.Empty }
                    : new GrantApplicationAssigneeDto(),

                // Collections
                ApplicationTag = rec.Tags
                    .Select(t => new ApplicationTagsDto
                    {
                        Id = t.Id,
                        ApplicationId = t.ApplicationId,
                        Tag = t.TagName != null ? new TagDto { Name = t.TagName } : null
                    }).ToList(),

                Assignees = rec.Assignments
                    .Select(a => new GrantApplicationAssigneeDto
                    {
                        Id = a.Id,
                        ApplicationId = a.ApplicationId,
                        AssigneeId = a.AssigneeId,
                        FullName = a.AssigneeName,
                        Duty = a.Duty
                    }).ToList(),

                ApplicationLinks = rec.Links
                    .Select(l => new ApplicationLinksDto
                    {
                        Id = l.Id,
                        ApplicationId = l.ApplicationId,
                        LinkedApplicationId = l.LinkedApplicationId,
                        LinkType = l.LinkType
                    }).ToList()
            };

            if (paymentsFeatureEnabled && paymentRollupBatch.Count > 0)
            {
                paymentRollupBatch.TryGetValue(rec.Id, out var rollup);
                appDto.PaymentInfo = new PaymentInfoDto
                {
                    ApprovedAmount = rec.ApprovedAmount,
                    TotalPaid = rollup?.TotalPaid ?? 0
                };
            }
            return appDto;

        }).ToList();

#pragma warning disable S125
        //Code is temporarily commented out as this will be the way to get the accurate count
        //once the core GrantApplications data table is moved server side from client side.
        //Until then, since it is client side and always requests all records at once to be
        //loaded, an extra round-trip to the database for a query is unnecessary.

        //var totalCount = await applicationRepository.GetCountAsync(input.SubmittedFromDate,input.SubmittedToDate);
#pragma warning restore S125
        var totalCount = appDtos.Count;

        return new PagedResultDto<GrantApplicationDto>(totalCount, appDtos);
    }

    private static string MapSubstatusDisplayValue(string subStatus)
    {
        if (subStatus == null) { return string.Empty; }
        var hasKey = AssessmentResultsOptionsList.SubStatusActionList.TryGetValue(subStatus, out string? subStatusValue);
        if (hasKey)
            return subStatusValue ?? string.Empty;
        else
            return string.Empty;
    }
    private static string MapDeclineRationalDisplayValue(string value)
    {
        if (value == null) { return string.Empty; }
        var hasKey = AssessmentResultsOptionsList.DeclineRationalActionList.TryGetValue(value, out string? subStatusValue);
        if (hasKey)
            return subStatusValue ?? string.Empty;
        else
            return string.Empty;
    }

    private static List<GrantApplicationAssigneeDto> BuildApplicationAssignees(IEnumerable<ApplicationAssignment>? applicationAssignments)
    {
        var appAssignmentDtos = new List<GrantApplicationAssigneeDto>();
        if (applicationAssignments != null)
        {
            foreach (var assignment in applicationAssignments)
            {
                appAssignmentDtos.Add(new GrantApplicationAssigneeDto()
                {
                    ApplicationId = assignment.ApplicationId,
                    AssigneeId = assignment.AssigneeId,
                    FullName = assignment.Assignee?.FullName ?? string.Empty,
                    Id = assignment.Id,
                    Duty = assignment.Duty
                });
            }
        }
        return appAssignmentDtos;
    }

    private static GrantApplicationAssigneeDto BuildApplicationOwner(Person? applicationOwner)
    {
        if (applicationOwner != null)
        {
            return new GrantApplicationAssigneeDto()
            {
                Id = applicationOwner.Id,
                FullName = applicationOwner.FullName
            };
        }
        return new GrantApplicationAssigneeDto();
    }

    public async Task<GrantApplicationDto> GetAsync(Guid id)
    {
        // NOTE: Changes to this method can impact Email Notification Templates
        var application = await applicationRepository.GetWithFullDetailsByIdAsync(id);

        if (application == null) return new GrantApplicationDto();

        var appDto = ObjectMapper.Map<Application, GrantApplicationDto>(application);

        appDto.StatusCode = application.ApplicationStatus.StatusCode;
        appDto.Status = application.ApplicationStatus.InternalStatus;

        var contactInfo = await applicationContactRepository.FirstOrDefaultAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.ContactInformation);
        if (contactInfo != null)
        {
            appDto.ContactName = contactInfo.ContactName;
            appDto.ContactEmail = contactInfo.ContactEmail;
            appDto.ContactTitle = contactInfo.ContactTitle;
            appDto.ContactBusinessPhone = contactInfo.ContactWorkPhone;
            appDto.ContactCellPhone = contactInfo.ContactMobilePhone;
        }
        else if (application.ApplicantAgent != null)
        {
            appDto.ContactName = application.ApplicantAgent.Name;
            appDto.ContactEmail = application.ApplicantAgent.Email;
            appDto.ContactTitle = application.ApplicantAgent.Title;
            appDto.ContactBusinessPhone = application.ApplicantAgent.Phone;
            appDto.ContactCellPhone = application.ApplicantAgent.Phone2;
        }

        var contact2 = await applicationContactRepository.FirstOrDefaultAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.Contact2);
        ApplicationContactDtoMapper.SetContact2(appDto, contact2);
        if (application.Applicant != null)
        {
            appDto.OrganizationName = application.Applicant.OrgName;
            appDto.OrgNumber = application.Applicant.OrgNumber;
            appDto.ApproxNumberOfEmployees = application.Applicant.ApproxNumberOfEmployees;
            appDto.OrgStatus = application.Applicant.OrgStatus;
            appDto.BusinessNumber = application.Applicant.BusinessNumber;
            appDto.NonRegOrgName = application.Applicant.NonRegOrgName;
            appDto.Sector = application.Applicant.Sector;
            appDto.OrganizationType = application.Applicant.OrganizationType;
            appDto.SubSector = application.Applicant.SubSector;
            appDto.SectorSubSectorIndustryDesc = application.Applicant.SectorSubSectorIndustryDesc;
        }

        if (await CanAccessAiOperationAsync(AIGenerationOperations.ApplicationAnalysis, requiresGeneratePermission: false))
        {
            appDto.AIAnalysisData = ParseAiAnalysisData(appDto.AIAnalysis);
        }
        else
        {
            appDto.AIAnalysis = null;
            appDto.AIAnalysisData = null;
        }

        return appDto;
    }

    public async Task<ApplicationForm?> GetApplicationFormAsync(Guid applicationFormId)
    {
        return await (await applicationFormRepository.GetQueryableAsync()).FirstOrDefaultAsync(s => s.Id == applicationFormId);
    }

    [Authorize(UnitySelector.Review.UpdatePolicy)]
    public async Task<GrantApplicationDto> UpdateAssessmentResultsAsync(Guid id, CreateUpdateAssessmentResultsDto input)
    {
        var application = await applicationRepository.GetAsync(id);

        var canUpdateApproval = await AuthorizationService.IsGrantedAsync(UnitySelector.Review.Approval.Update.Default);
        var canUpdateAssessmentResults = await CurrentUserCanUpdateAssessmentFieldsAsync();

        await SanitizeApprovalZoneInputs(input, application);
        await SanitizeAssessmentResultsZoneInputs(input, application);

        // Fields belonging to a zone the user cannot update keep their current values
        if (!canUpdateApproval)
        {
            RetainApprovalZoneValues(input, application);
        }

        if (!canUpdateAssessmentResults)
        {
            RetainAssessmentResultsZoneValues(input, application);
        }

        application.ValidateAndSetDueDate(input.DueDate);
        application.UpdateAlwaysChangeableFields(
            input.Notes,
            input.SubStatus,
            input.LikelihoodOfFunding,
            input.TotalProjectBudget,
            input.NotificationDate,
            input.RiskRanking
        );

        if (application.IsInFinalDecisionState())
        {
            if (await AuthorizationService.IsGrantedAsync(UnitySelector.Review.Approval.Update.UpdateFinalStateFields))
            {
                application.UpdateApprovalFieldsRequiringPostEditPermission(input.ApprovedAmount);
            }

            if (await AuthorizationService.IsGrantedAsync(UnitySelector.Review.AssessmentResults.Update.UpdateFinalStateFields))
            {
                application.UpdateAssessmentResultFieldsRequiringPostEditPermission(input.RequestedAmount, input.TotalScore);
            }
        }
        else
        {
            if (canUpdateApproval)
            {
                application.ValidateAndSetFinalDecisionDate(input.FinalDecisionDate);
                application.UpdateApprovalFieldsRequiringPostEditPermission(input.ApprovedAmount);
            }

            if (canUpdateAssessmentResults)
            {
                application.UpdateAssessmentResultFieldsRequiringPostEditPermission(input.RequestedAmount, input.TotalScore);
                application.UpdateFieldsOnlyForPreFinalDecision(
                    input.DueDiligenceStatus,
                    input.RecommendedAmount,
                    input.DeclineRational
                );

                application.UpdateAssessmentResultStatus(input.AssessmentResultStatus);

                if (await ZoneChecker.IsEnabledAsync(UnitySelector.Review.AssessmentResults.Default, application.ApplicationFormId)
                    && await AuthorizationService.IsGrantedAsync(UnitySelector.Review.AssessmentResults.Update.UpdateEligibleForRenewal))
                {
                    application.UpdateEligibleForRenewal(input.EligibleForRenewal);
                }
            }
        }

        // Handle custom fields for assessment info
        if (canUpdateAssessmentResults && HasCustomFields(input))
        {
            await PublishCustomFieldsAsync(application.Id, input);
        }

        await applicationRepository.UpdateAsync(application);
        return await MapApplicationWithContact2Async(application);
    }

    [Authorize(UnitySelector.Review.AssessmentResults.Update.Default)]
    public async Task<GrantApplicationDto> UpdateExternalStatusVisibilityAsync(Guid id, bool externalStatusVisibility)
    {
        var application = await applicationRepository.GetAsync(id);
        application.ExternalStatusVisibility = externalStatusVisibility;
        await applicationRepository.UpdateAsync(application);
        return await MapApplicationWithContact2Async(application);
    }

    private async Task PublishCustomFieldsAsync(Guid applicationId, UpdateProjectInfoDto dto)
    {
        if (dto.WorksheetIds?.Count > 0)
        {
            foreach (var worksheetId in dto.WorksheetIds)
            {
                var worksheetFields = ExtractCustomFieldsForWorksheet(dto.CustomFields, worksheetId);
                if (worksheetFields.Count > 0)
                {
                    await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.ProjectInfoUiAnchor, new CustomDataFieldDto
                    {
                        WorksheetId = worksheetId,
                        CustomFields = worksheetFields,
                        CorrelationId = dto.CorrelationId
                    });
                }
            }
        }
        else if (dto.WorksheetId != Guid.Empty)
        {
            await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.ProjectInfoUiAnchor, dto);
        }
    }

    private async Task PublishCustomFieldsAsync(Guid applicationId, CreateUpdateAssessmentResultsDto dto)
    {
        if (dto.WorksheetIds?.Count > 0)
        {
            foreach (var worksheetId in dto.WorksheetIds)
            {
                var worksheetFields = ExtractCustomFieldsForWorksheet(dto.CustomFields, worksheetId);
                if (worksheetFields.Count > 0)
                {
                    await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.AssessmentInfoUiAnchor, new CustomDataFieldDto
                    {
                        WorksheetId = worksheetId,
                        CustomFields = worksheetFields,
                        CorrelationId = dto.CorrelationId
                    });
                }
            }
        }
        else if (dto.WorksheetId != Guid.Empty)
        {
            await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.AssessmentInfoUiAnchor, dto);
        }
    }

    private async Task SanitizeApprovalZoneInputs(CreateUpdateAssessmentResultsDto input, Application application)
    {
        // Approval Zone Fields - Disabled Inputs
        input.ApprovedAmount ??= application.ApprovedAmount;

        // Sanitize if zone is disabled
        if (!await ZoneChecker.IsEnabledAsync(UnitySelector.Review.Approval.Default, application.ApplicationFormId))
        {
            input.SubStatus ??= application.SubStatus;
            input.FinalDecisionDate ??= application.FinalDecisionDate;
            input.Notes ??= application.Notes;
        }
        else
        {
            // Sanitize if zone is enabled but fields are disabled
            if (application.IsInFinalDecisionState())
            {
                input.FinalDecisionDate ??= application.FinalDecisionDate;
            }
        }
    }

    private async Task SanitizeAssessmentResultsZoneInputs(CreateUpdateAssessmentResultsDto input, Application application)
    {
        // Approval Zone Fields - Disabled Inputs
        input.RequestedAmount ??= application.RequestedAmount;
        input.TotalProjectBudget ??= application.TotalProjectBudget;
        input.RecommendedAmount ??= application.RecommendedAmount;
        input.TotalScore ??= application.TotalScore;

        // Sanitize if zone is disabled
        if (!await ZoneChecker.IsEnabledAsync(UnitySelector.Review.AssessmentResults.Default, application.ApplicationFormId))
        {
            input.LikelihoodOfFunding ??= application.LikelihoodOfFunding;
            input.RiskRanking ??= application.RiskRanking;
            input.DueDiligenceStatus ??= application.DueDiligenceStatus;
            input.AssessmentResultStatus ??= application.AssessmentResultStatus;
            input.DeclineRational ??= application.DeclineRational;

            input.NotificationDate ??= application.NotificationDate;
            input.DueDate ??= application.DueDate;
        }
        else
        {
            // Sanitize if zone is enabled but fields are disabled
            if (application.IsInFinalDecisionState())
            {
                input.LikelihoodOfFunding ??= application.LikelihoodOfFunding;
                input.RiskRanking ??= application.RiskRanking;
                input.DueDiligenceStatus ??= application.DueDiligenceStatus;
                input.AssessmentResultStatus ??= application.AssessmentResultStatus;
                input.DeclineRational ??= application.DeclineRational;
            }
        }
    }

    private static void RetainApprovalZoneValues(CreateUpdateAssessmentResultsDto input, Application application)
    {
        input.ApprovedAmount = application.ApprovedAmount;
        input.SubStatus = application.SubStatus;
        input.FinalDecisionDate = application.FinalDecisionDate;
        input.Notes = application.Notes;
    }

    private static void RetainAssessmentResultsZoneValues(CreateUpdateAssessmentResultsDto input, Application application)
    {
        input.RequestedAmount = application.RequestedAmount;
        input.TotalProjectBudget = application.TotalProjectBudget;
        input.RecommendedAmount = application.RecommendedAmount;
        input.TotalScore = application.TotalScore;
        input.LikelihoodOfFunding = application.LikelihoodOfFunding;
        input.RiskRanking = application.RiskRanking;
        input.DueDiligenceStatus = application.DueDiligenceStatus;
        input.AssessmentResultStatus = application.AssessmentResultStatus;
        input.DeclineRational = application.DeclineRational;
        input.NotificationDate = application.NotificationDate;
        input.DueDate = application.DueDate;
        input.EligibleForRenewal = application.EligibleForRenewal;
    }

    private async Task<bool> CurrentUserCanUpdateAssessmentFieldsAsync()
    {
        return await AuthorizationService.IsGrantedAsync(UnitySelector.Review.AssessmentResults.Update.Default);
    }

    [Authorize(UnitySelector.Project.UpdatePolicy)]
    public async Task<GrantApplicationDto> UpdateProjectInfoAsync(Guid id, CreateUpdateProjectInfoDto input)
    {
        // Check if the user has the required permissions to update Project Info for either fieldset zone
        var hasSummaryPermission = await AuthorizationService.IsGrantedAsync(UnitySelector.Project.Summary.Update.Default);
        var hasLocationPermission = await AuthorizationService.IsGrantedAsync(UnitySelector.Project.Location.Update.Default);

        if (!hasSummaryPermission || !hasLocationPermission)
        {
            throw new AbpAuthorizationException("The user doesn't have the required permissions to update Project Info.");
        }

        var application = await applicationRepository.GetAsync(id);

        var hasSummaryZone = await ZoneChecker.IsEnabledAsync(UnitySelector.Project.Summary.Default, application.ApplicationFormId);
        var hasLocationZone = await ZoneChecker.IsEnabledAsync(UnitySelector.Project.Location.Default, application.ApplicationFormId);

        if (!hasSummaryZone || !hasLocationZone)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.ProjectInfoZonesNotEnabled);
        }

        SanitizeProjectInfoDisabledInputs(input, application);

        var percentageTotalProjectBudget = (input.TotalProjectBudget == 0 || input.TotalProjectBudget == null) ? 0 : decimal.Multiply(decimal.Divide(input.RequestedAmount ?? 0, input.TotalProjectBudget ?? 0), 100).To<double>();

        application.ProjectSummary = input.ProjectSummary;
        application.ProjectName = input.ProjectName ?? string.Empty;
        application.RequestedAmount = input.RequestedAmount ?? 0;
        application.TotalProjectBudget = input.TotalProjectBudget ?? 0;
        application.ProjectStartDate = input.ProjectStartDate;
        application.ProjectEndDate = input.ProjectEndDate;
        application.PercentageTotalProjectBudget = Math.Round(percentageTotalProjectBudget, 2);
        application.ProjectFundingTotal = input.ProjectFundingTotal;
        application.Community = input.Community;
        application.CommunityPopulation = input.CommunityPopulation;
        application.Acquisition = input.Acquisition;
        application.Forestry = input.Forestry;
        application.ForestryFocus = input.ForestryFocus;
        application.EconomicRegion = input.EconomicRegion;
        application.ElectoralDistrict = input.ElectoralDistrict;
        application.RegionalDistrict = input.RegionalDistrict;
        application.Place = input.Place;

        // Handle custom fields for project info
        if (input.CustomFields != null && HasValue(input.CustomFields) && input.CorrelationId != Guid.Empty)
        {
            // Handle multiple worksheets
            if (input.WorksheetIds?.Count > 0)
            {
                foreach (var worksheetId in input.WorksheetIds)
                {
                    var worksheetCustomFields = ExtractCustomFieldsForWorksheet(input.CustomFields, worksheetId);
                    if (worksheetCustomFields.Count > 0)
                    {
                        var worksheetData = new CustomDataFieldDto
                        {
                            WorksheetId = worksheetId,
                            CustomFields = worksheetCustomFields,
                            CorrelationId = input.CorrelationId
                        };
                        await PublishCustomFieldUpdatesAsync(application.Id, FlexConsts.ProjectInfoUiAnchor, worksheetData);
                    }
                }
            }
            // Fallback for single worksheet (backward compatibility)
            else if (input.WorksheetId != Guid.Empty)
            {
                await PublishCustomFieldUpdatesAsync(application.Id, FlexConsts.ProjectInfoUiAnchor, input);
            }
        }

        await applicationRepository.UpdateAsync(application);

        return await MapApplicationWithContact2Async(application);
    }

    private static void SanitizeProjectInfoDisabledInputs(CreateUpdateProjectInfoDto input, Application application)
    {
        // Cater for disabled fields that are not serialized with post - fall back to the previous value, these should be 0 from the API call
        input.TotalProjectBudget ??= application.TotalProjectBudget;
        input.RequestedAmount ??= application.RequestedAmount;
        input.ProjectFundingTotal ??= application.ProjectFundingTotal;
    }

    [Authorize(UnitySelector.Project.UpdatePolicy)]
    public async Task<GrantApplicationDto> UpdatePartialProjectInfoAsync(Guid id, PartialUpdateDto<UpdateProjectInfoDto> input)
    {
        var application = await applicationRepository.GetAsync(id)
            ?? throw new EntityNotFoundException($"Application with ID {id} not found.");

        // Map incoming values
        ObjectMapper.Map<UpdateProjectInfoDto, Application>(input.Data, application);

        // Explicitly clear properties that were set to null in the update
        ApplyExplicitNulls(input, application);

        // Update derived values
        application.UpdatePercentageTotalProjectBudget();

        // Handle custom fields
        if (HasCustomFields(input.Data))
        {
            await PublishCustomFieldsAsync(application.Id, input.Data);
        }

        await applicationRepository.UpdateAsync(application);
        return await MapApplicationWithContact2Async(application);
    }

    private static void ApplyExplicitNulls(PartialUpdateDto<UpdateProjectInfoDto> input, Application application)
    {
        var dtoProps = typeof(UpdateProjectInfoDto)
            .GetProperties()
            .ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);

        var appProps = typeof(Application)
            .GetProperties()
            .ToDictionary(p => p.Name, p => p);

        foreach (var field in input.ModifiedFields)
        {
            if (dtoProps.TryGetValue(field, out var dtoProp) &&
                dtoProp.GetValue(input.Data) == null &&
                appProps.TryGetValue(dtoProp.Name, out var appProp) &&
                appProp.CanWrite)
            {
                appProp.SetValue(application, GetDefaultValue(appProp.PropertyType));
            }
        }
    }

    private static bool HasCustomFields<T>(T dto)
        where T : class
    {
        var correlationIdProp = typeof(T).GetProperty("CorrelationId");
        var customFieldsProp = typeof(T).GetProperty("CustomFields");

        if (correlationIdProp == null || customFieldsProp == null)
            return false;

        var correlationId = (Guid)(correlationIdProp.GetValue(dto) ?? Guid.Empty);
        if (correlationId == Guid.Empty)
            return false;

        if (customFieldsProp.GetValue(dto) is JsonElement el)
            return el.ValueKind != JsonValueKind.Undefined && HasValue(el);

        return false;
    }


    private static object? GetDefaultValue(Type type) =>
        type.IsValueType && Nullable.GetUnderlyingType(type) == null
            ? Activator.CreateInstance(type)
            : null;

    private static bool HasValue(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Any(),
            JsonValueKind.Array => element.EnumerateArray().Any(),
            JsonValueKind.String => !string.IsNullOrWhiteSpace(element.GetString()),
            JsonValueKind.Number => true,
            JsonValueKind.True => true,
            JsonValueKind.False => true,
            _ => false
        };

    // Overload for object/dynamic input (safer)
    private static bool HasValue(object? element) => element switch
    {
        null => false,
        JsonElement el => HasValue(el),
        string s => !string.IsNullOrWhiteSpace(s),
        IEnumerable<object> e => e.Any(),
        _ => true
    };


    // Funding Agreement tab permission is required for worksheet edits; Edit Contract (a child of it) additionally gates the contract fields
    [Authorize(UnitySelector.Funding.Default)]
    public async Task<GrantApplicationDto> UpdateFundingAgreementInfoAsync(Guid id, CreateUpdateFundingAgreementInfoDto input)
    {
        var application = await applicationRepository.GetAsync(id);

        // Contract fields are only editable with the Edit Contract permission and an enabled Contract zone;
        // otherwise the fieldset is disabled client-side and its (unposted) values must not overwrite existing data
        var canUpdateContract = await AuthorizationService.IsGrantedAsync(UnitySelector.Funding.Agreement.Update)
            && await ZoneChecker.IsEnabledAsync(UnitySelector.Funding.Agreement.Default, application.ApplicationFormId);

        // Update simple fields
        if (canUpdateContract &&
            (application.ContractNumber != input.ContractNumber ||
            application.ContractExecutionDate != input.ContractExecutionDate))
        {
            application.ContractNumber = input.ContractNumber;
            application.ContractExecutionDate = input.ContractExecutionDate;
        }

        // Handle custom fields
        if (HasValue(input.CustomFields) && input.CorrelationId != Guid.Empty)
        {
            if (input.WorksheetIds?.Count > 0)
            {
                foreach (var worksheetId in input.WorksheetIds)
                {
                    var worksheetCustomFields = ExtractCustomFieldsForWorksheet(input.CustomFields, worksheetId);
                    if (worksheetCustomFields.Count > 0)
                    {
                        var worksheetData = new CustomDataFieldDto
                        {
                            WorksheetId = worksheetId,
                            CustomFields = worksheetCustomFields,
                            CorrelationId = input.CorrelationId
                        };

                        await PublishCustomFieldUpdatesAsync(
                            application.Id,
                            FlexConsts.FundingAgreementInfoUiAnchor,
                            worksheetData
                        );
                    }
                }
            }
            else if (input.WorksheetId != Guid.Empty) // backward compatibility
            {
                await PublishCustomFieldUpdatesAsync(
                    application.Id,
                    FlexConsts.FundingAgreementInfoUiAnchor,
                    input
                );
            }
        }

        await applicationRepository.UpdateAsync(application);
        return await MapApplicationWithContact2Async(application);
    }

    /// <summary>
    /// Update the supplier number for the applicant associated with the application.
    /// </summary>
    [Authorize(UnitySelector.Payment.Supplier.Update)]
    public async Task UpdateSupplierNumberAsync(Guid applicationId, string? supplierNumber)
    {
        // Could be moved to payments module but dependency on ApplicationId
        // Integrate with payments module to update / insert supplier
        var application = await applicationRepository.GetAsync(applicationId);
        if (await FeatureChecker.IsEnabledAsync(PaymentConsts.UnityPaymentsFeature) && application != null)
        {
            await applicantSupplierService.EnsureNoPendingPaymentsForApplicantAsync(application.ApplicantId);

            // Handle both clearing (null/empty) and updating supplier number
            if (string.IsNullOrWhiteSpace(supplierNumber))
            {
                await applicantSupplierService.ClearApplicantSupplierAsync(application.ApplicantId);
            }
            else
            {
                // Update supplier number
                await applicantSupplierService.UpdateApplicantSupplierNumberAsync(application.ApplicantId, supplierNumber, applicationId);
            }
        }
    }

    protected virtual async Task PublishCustomFieldUpdatesAsync(Guid applicationId,
        string uiAnchor,
        CustomDataFieldDto input)
    {
        if (await FeatureChecker.IsEnabledAsync("Unity.Flex"))
        {
            if (input.CorrelationId != Guid.Empty)
            {
                await LocalEventBus.PublishAsync(new PersistWorksheetIntanceValuesEto()
                {
                    InstanceCorrelationId = applicationId,
                    InstanceCorrelationProvider = CorrelationConsts.Application,
                    SheetCorrelationId = input.CorrelationId,
                    SheetCorrelationProvider = CorrelationConsts.FormVersion,
                    UiAnchor = uiAnchor,
                    CustomFields = input.CustomFields,
                    WorksheetId = input.WorksheetId
                });
            }
            else
            {
                Logger.LogError("Unable to resolve for version");
            }
        }
    }

    protected virtual async Task UpdateApplicantAddresses(Guid applicationId, CreateUpdateApplicantInfoDto input)
    {
        List<ApplicantAddress> applicantAddresses = await applicantAddressRepository.FindByApplicantIdAndApplicationIdAsync(input.ApplicantId, applicationId);
        if (applicantAddresses != null)
        {
            await UpsertAddress(input, applicantAddresses, AddressType.MailingAddress, input.ApplicantId, applicationId);
            await UpsertAddress(input, applicantAddresses, AddressType.PhysicalAddress, input.ApplicantId, applicationId);
        }
    }

    protected virtual async Task UpsertAddress(CreateUpdateApplicantInfoDto input, List<ApplicantAddress> applicantAddresses, AddressType applicantAddressType, Guid applicantId, Guid applicationId)
    {
        ApplicantAddress? dbAddress = applicantAddresses.Find(address => address.AddressType == applicantAddressType && address.ApplicationId == applicationId);

        if (dbAddress != null)
        {
            MapApplicantAddress(input, applicantAddressType, dbAddress);
            await applicantAddressRepository.UpdateAsync(dbAddress);
        }
        else
        {
            var newAddress = new ApplicantAddress() { AddressType = applicantAddressType, ApplicantId = applicantId, ApplicationId = applicationId };
            MapApplicantAddress(input, applicantAddressType, newAddress);
            await applicantAddressRepository.InsertAsync(newAddress);
        }
    }

    private static void MapApplicantAddress(CreateUpdateApplicantInfoDto input, AddressType applicantAddressType, ApplicantAddress address)
    {
        switch (applicantAddressType)
        {
            case AddressType.MailingAddress:
                address.AddressType = AddressType.MailingAddress;
                address.Street = input.MailingAddressStreet ?? "";
                address.Street2 = input.MailingAddressStreet2 ?? "";
                address.Unit = input.MailingAddressUnit ?? "";
                address.City = input.MailingAddressCity ?? "";
                address.Province = input.MailingAddressProvince ?? "";
                address.Postal = input.MailingAddressPostalCode ?? "";
                break;
            case AddressType.PhysicalAddress:
                address.AddressType = AddressType.PhysicalAddress;
                address.Street = input.PhysicalAddressStreet ?? "";
                address.Street2 = input.PhysicalAddressStreet2 ?? "";
                address.Unit = input.PhysicalAddressUnit ?? "";
                address.City = input.PhysicalAddressCity ?? "";
                address.Province = input.PhysicalAddressProvince ?? "";
                address.Postal = input.PhysicalAddressPostalCode ?? "";
                break;
        }
    }

    public async Task<ApplicationFormSubmission> GetFormSubmissionByApplicationId(Guid applicationId)
    {
        ApplicationFormSubmission applicationFormSubmission = new();
        var application = await applicationRepository.FindAsync(applicationId, false);
        if (application != null)
        {
            IQueryable<ApplicationFormSubmission> queryableFormSubmissions = await applicationFormSubmissionRepository.GetQueryableAsync();
            if (queryableFormSubmissions != null)
            {
                var dbResult = await queryableFormSubmissions
                    .FirstOrDefaultAsync(a => a.ApplicationId.Equals(applicationId));

                if (dbResult != null)
                {
                    applicationFormSubmission = dbResult;
                }
            }
        }
        else
        {
            Logger.LogWarning("Application {ApplicationId} was not found while retrieving its form submission.", applicationId);
        }

        return applicationFormSubmission;
    }

    public async Task UpdateApplicationStatus(Guid[] applicationIds, Guid statusId)
    {
        foreach (Guid applicationId in applicationIds)
        {
            try
            {
                var application = await applicationRepository.GetAsync(applicationId, false);
                if (application != null)
                {
                    application.ApplicationStatusId = statusId;
                    await applicationRepository.UpdateAsync(application);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.ToString());
            }
        }
    }

    private async Task<GrantApplicationDto> MapApplicationWithContact2Async(Application application)
    {
        var result = ObjectMapper.Map<Application, GrantApplicationDto>(application);
        var contact = await applicationContactRepository.FirstOrDefaultAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.Contact2);
        ApplicationContactDtoMapper.SetContact2(result, contact);
        return result;
    }

    private async Task PopulateContact2Async(List<GrantApplicationDto> applications)
    {
        if (applications.Count == 0) return;

        var ids = applications.Select(application => application.Id).ToList();
        var contacts = await applicationContactRepository.GetListAsync(c =>
            ids.Contains(c.ApplicationId) && c.ContactType == ApplicationContactOptionList.Contact2);
        var byApplication = contacts.GroupBy(contact => contact.ApplicationId)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var application in applications)
        {
            byApplication.TryGetValue(application.Id, out var contact);
            ApplicationContactDtoMapper.SetContact2(application, contact);
        }
    }

    public async Task<List<GrantApplicationDto>> GetApplicationListAsync(List<Guid> applicationIds)
    {
        var applications = await
            (await applicationRepository.WithDetailsAsync())
            .OrderBy(s => s.Id)
            .Where(s => applicationIds.Contains(s.Id))
            .ToListAsync();

        var results = ObjectMapper.Map<List<Application>, List<GrantApplicationDto>>(applications);
        await PopulateContact2Async(results);
        return results;
    }

    public async Task<IList<GrantApplicationDto>> GetApplicationDetailsListAsync(List<Guid> applicationIds)
    {
        var query = from application in await applicationRepository.GetQueryableAsync()
                    join appStatus in await applicationStatusRepository.GetQueryableAsync() on application.ApplicationStatusId equals appStatus.Id
                    join applicant in await applicantRepository.GetQueryableAsync() on application.ApplicantId equals applicant.Id
                    join applicationForm in await applicationFormRepository.GetQueryableAsync() on application.ApplicationFormId equals applicationForm.Id
                    where applicationIds.Contains(application.Id)
                    select new
                    {
                        application,
                        appStatus,
                        applicant,
                        applicationForm
                    };

        var result = query

                .OrderBy(s => s.application.Id)
                .GroupBy(s => s.application.Id)
                .AsEnumerable()
                .ToList();

        var appDtos = new List<GrantApplicationDto>();

        foreach (var grouping in result)
        {
            var appDto = ObjectMapper.Map<Application, GrantApplicationDto>(grouping.First().application);
            appDto.Status = grouping.First().appStatus.InternalStatus;
            appDto.StatusCode = grouping.First().appStatus.StatusCode;
            appDto.Applicant = ObjectMapper.Map<Applicant, GrantApplicationApplicantDto>(grouping.First().applicant);
            appDto.ApplicationForm = ObjectMapper.Map<ApplicationForm, ApplicationFormDto>(grouping.First().applicationForm);
            appDtos.Add(appDto);
        }

        await PopulateContact2Async(appDtos);
        return [.. appDtos];
    }

    [Authorize(GrantApplicationPermissions.Assignments.AssignInitial)]
    public async Task InsertOwnerAsync(Guid applicationId, Guid? assigneeId)
    {
        try
        {
            var application = await applicationRepository.GetAsync(applicationId, false);
            if (application != null)
            {
                application.OwnerId = assigneeId;
                await applicationRepository.UpdateAsync(application);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.ToString());
        }
    }

    [Authorize(GrantApplicationPermissions.Assignments.AssignInitial)]
    public async Task DeleteOwnerAsync(Guid applicationId)
    {
        try
        {
            var application = await applicationRepository.GetAsync(applicationId, false);
            if (application != null)
            {
                application.OwnerId = null;
                await applicationRepository.UpdateAsync(application);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.ToString());
        }
    }

    [HttpPut]
    [Authorize(GrantApplicationPermissions.Assignments.AssignInitial)]
    public async Task UpdateAssigneesAsync(dynamic modifiedAssignees)
    {
        var dynamicObject = JsonConvert.DeserializeObject<dynamic>(modifiedAssignees);
        if (dynamicObject is IEnumerable)
        {
            Guid previousApplicationId = Guid.Empty;
            foreach (JProperty item in dynamicObject)
            {
                Guid currentApplicationId = Guid.Parse(item.Name);
                if (currentApplicationId != previousApplicationId)
                {
                    var assignees = new List<(Guid? assigneeId, string? fullName)>();

                    foreach (JToken assigneeToken in item.Value.Children())
                    {
                        string? assigneeId = assigneeToken.Value<string?>("assigneeId") ?? null;
                        string? fullName = assigneeToken.Value<string?>("fullName") ?? null;
                        assignees.Add(new(assigneeId != null ? Guid.Parse(assigneeId) : null, fullName));
                    }

                    await applicationManager.SetAssigneesAsync(currentApplicationId, assignees);
                }

                previousApplicationId = currentApplicationId;
            }
        }
    }

    public async Task<ApplicationStatusDto> GetApplicationStatusAsync(Guid id)
    {
        var application = await applicationRepository.GetAsync(id, true);
        return ObjectMapper.Map<ApplicationStatus, ApplicationStatusDto>(await applicationStatusRepository.GetAsync(application.ApplicationStatusId));
    }

    public async Task<Guid?> GetAccountCodingIdFromFormIdAsync(Guid formId)
    {
        ApplicationForm? form = await applicationFormRepository.GetAsync(formId, true);
        if (form == null)
        {
            return null;
        }

        return form.AccountCodingId;
    }



    public async Task<bool> IsApplicantRedStopAsync(Guid applicationId)
    {
        var application = await applicationRepository.GetAsync(applicationId, true);
        return application.Applicant != null && application.Applicant.RedStop == true;
    }

    #region APPLICATION WORKFLOW
    /// <summary>
    /// Fetches the list of actions and their status context for a given application.
    /// </summary>
    /// <param name="applicationId">The application</param>
    /// <returns>A list of application actions with their state machine permitted and authorization status.</returns>
    public async Task<ListResultDto<ApplicationActionDto>> GetActions(Guid applicationId, bool includeInternal = false)
    {
        if (await featureChecker.IsEnabledAsync(SpecializationConsts.Onboarding))
        {
            var onboardingManager = LazyServiceProvider.LazyGetRequiredService<OnboardingApplicationManager>();
            var onboardingActionList = await onboardingManager.GetActions(applicationId);
            var onboardingDtos = ObjectMapper.Map<List<ApplicationActionResultItem>, List<ApplicationActionDto>>(onboardingActionList);
            foreach (var item in onboardingDtos)
                item.IsAuthorized = true;
            return new ListResultDto<ApplicationActionDto>(onboardingDtos);
        }

        var actionList = await applicationManager.GetActions(applicationId);
        var application = await applicationRepository.GetAsync(applicationId, true);

        // Note: Remove internal state change actions that are side-effects of domain events
        var externalActionsList = actionList.Where(a => includeInternal || !a.IsInternal).ToList();
        var actionDtos = ObjectMapper.Map<
            List<ApplicationActionResultItem>,
            List<ApplicationActionDto>>(externalActionsList);

        // NOTE: Authorization is applied on the AppService layer and is false by default
        // AUTHORIZATION HANDLING
        bool isRedStop = application.Applicant != null && application.Applicant.RedStop == true;
        foreach (var item in actionDtos)
        {
            item.IsPermitted = !isRedStop && item.IsPermitted && (await AuthorizationService.IsGrantedAsync(application, GetActionAuthorizationRequirement(item.ApplicationAction)));
            item.IsAuthorized = true;
        }

        return new ListResultDto<ApplicationActionDto>(actionDtos);
    }

    private static OperationAuthorizationRequirement GetActionAuthorizationRequirement(GrantApplicationAction triggerAction)
    {
        return new OperationAuthorizationRequirement { Name = triggerAction.ToString() };
    }

    /// <summary>
    /// Transitions the Application workflow state machine given an action.
    /// </summary>
    /// <param name="applicationId">The application</param>
    /// <param name="triggerAction">The action to be invoked on an Application</param>
    /// <param name="input">Optional values required by the target action</param>
    public async Task<GrantApplicationDto> TriggerAction(Guid applicationId, GrantApplicationAction triggerAction, TriggerActionInputDto? input = null)
    {
        if (await featureChecker.IsEnabledAsync(SpecializationConsts.Onboarding))
        {
            var onboardingManager = LazyServiceProvider.LazyGetRequiredService<OnboardingApplicationManager>();
            var onboardingApplication = await onboardingManager.TriggerAction(applicationId, triggerAction);
            var applicationChangedEvent = new ApplicationChangedEvent
            {
                Action = triggerAction,
                ApplicationId = applicationId,
                ApplicationStatusId = onboardingApplication.ApplicationStatusId
            };
            await PublishApplicationChangedEventAfterCommitAsync(applicationChangedEvent, unitOfWorkManager);
            return await MapApplicationWithContact2Async(onboardingApplication);
        }

        // AUTHORIZATION HANDLING
        var application = await applicationRepository.GetAsync(applicationId, true);
        if (!await AuthorizationService.IsGrantedAsync(application, GetActionAuthorizationRequirement(triggerAction)))
        {
            throw new UnauthorizedAccessException();
        }

        // RED STOP CHECK: Block all status actions when the applicant has RedStop = true
        if (application.Applicant != null && application.Applicant.RedStop == true)
        {
            throw new UserFriendlyException(L["GrantApplication:ActionButton.RedStopWarning"]);
        }

        application = await applicationManager.TriggerAction(applicationId, triggerAction, input?.FinalDecisionDate, input?.DeclineRational);

        await PublishApplicationChangedEventAfterCommitAsync(
            new ApplicationChangedEvent
            {
                ApplicationId = applicationId,
                Action = triggerAction,
                ApplicationStatusId = application.ApplicationStatusId,
                TenantId = CurrentTenant.Id
            },
            unitOfWorkManager
        );

        return await MapApplicationWithContact2Async(application);
    }

    private Task PublishApplicationChangedEventAfterCommitAsync(
        ApplicationChangedEvent applicationChangedEvent,
        IUnitOfWorkManager unitOfWorkManager)
    {
        var unitOfWork = unitOfWorkManager.Current;
        if (unitOfWork == null)
        {
            return LocalEventBus.PublishAsync(applicationChangedEvent);
        }

        unitOfWork.OnCompleted(() => LocalEventBus.PublishAsync(applicationChangedEvent));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Generate a Mermaid graph from the Asssessment workflow.
    /// </summary>
    public string? GetWorkflowDiagram(bool isDirectApproval)
    {
        return applicationManager.GetWorkflowDiagram(isDirectApproval);
    }

    #endregion APPLICATION WORKFLOW

    public async Task<List<GrantApplicationLiteDto>> GetAllApplicationsAsync()
    {

        var applicationsQuery = await applicationRepository.GetQueryableAsync();
        var applicantsQuery = await applicantRepository.GetQueryableAsync();

        var query = from applications in applicationsQuery
                    join applicant in applicantsQuery on applications.ApplicantId equals applicant.Id into applicantGroup
                    from applicant in applicantGroup.DefaultIfEmpty()
                    select new GrantApplicationLiteDto
                    {
                        Id = applications.Id,
                        ProjectName = applications.ProjectName,
                        ReferenceNo = applications.ReferenceNo,
                        UnityApplicationId = applications.UnityApplicationId ?? string.Empty,
                        ApplicantName = applicant != null ? (applicant.ApplicantName ?? GrantManagerConsts.UnknownValue) : GrantManagerConsts.UnknownValue,
                        OrganizationName = applicant != null ? (applicant.OrgName ?? string.Empty) : string.Empty,
                        UnityApplicantId = applicant != null ? (applicant.UnityApplicantId ?? string.Empty) : string.Empty,
                        ExternalStatusVisibility = applications.ExternalStatusVisibility
                    };

        return await query.ToListAsync();
    }

    public async Task<GrantApplicationLiteDto> GetBasicAsync(Guid id)
    {
        var applicationsQuery = await applicationRepository.GetQueryableAsync();
        var applicantsQuery = await applicantRepository.GetQueryableAsync();

        var query = from applications in applicationsQuery
                    join applicant in applicantsQuery on applications.ApplicantId equals applicant.Id into applicantGroup
                    from applicant in applicantGroup.DefaultIfEmpty()
                    where applications.Id == id
                    select new GrantApplicationLiteDto
                    {
                        Id = applications.Id,
                        ProjectName = applications.ProjectName,
                        ReferenceNo = applications.ReferenceNo,
                        UnityApplicationId = applications.UnityApplicationId ?? string.Empty,
                        ApplicantName = applicant != null ? (applicant.ApplicantName ?? GrantManagerConsts.UnknownValue) : GrantManagerConsts.UnknownValue,
                        OrganizationName = applicant != null ? (applicant.OrgName ?? string.Empty) : string.Empty,
                        UnityApplicantId = applicant != null ? (applicant.UnityApplicantId ?? string.Empty) : string.Empty,
                        ExternalStatusVisibility = applications.ExternalStatusVisibility
                    };

        return await query.FirstOrDefaultAsync() ?? throw new EntityNotFoundException();
    }

    private static Dictionary<string, object> ExtractCustomFieldsForWorksheet(dynamic customFields, Guid worksheetId)
    {
        var result = new Dictionary<string, object>();
        var worksheetSuffix = $".{worksheetId}";

        if (customFields is JsonElement jsonElement)
        {
            result = jsonElement.EnumerateObject()
                .Where(property => property.Name.EndsWith(worksheetSuffix))
                .ToDictionary(
                    property => property.Name[..^worksheetSuffix.Length],
                    property => property.Value.ValueKind == JsonValueKind.String ? (object)property.Value.GetString()! : string.Empty
                );
        }

        return result;
    }

    public async Task<string> DismissAIAnalysisItemAsync(Guid applicationId, string itemId)
    {
        await EnsureAiOperationAccessAsync(AIGenerationOperations.ApplicationAnalysis, requiresGeneratePermission: true);
        return await UpdateAIAnalysisItemDismissedStateAsync(applicationId, itemId, isDismissed: true);
    }

    public async Task<string> RestoreAIAnalysisItemAsync(Guid applicationId, string itemId)
    {
        await EnsureAiOperationAccessAsync(AIGenerationOperations.ApplicationAnalysis, requiresGeneratePermission: true);
        return await UpdateAIAnalysisItemDismissedStateAsync(applicationId, itemId, isDismissed: false);
    }

    private async Task<string> UpdateAIAnalysisItemDismissedStateAsync(Guid applicationId, string itemId, bool isDismissed)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            throw new UserFriendlyException("AI analysis item id is required.");
        }

        var application = await applicationRepository.GetAsync(applicationId);

        if (string.IsNullOrEmpty(application.AIAnalysis))
        {
            throw new UserFriendlyException("No AI analysis available for this application.");
        }

        try
        {
            var updatedAnalysis = SetAnalysisItemDismissedState(application.AIAnalysis, itemId, isDismissed);
            application.AIAnalysis = updatedAnalysis;
            await applicationRepository.UpdateAsync(application);
            return updatedAnalysis;
        }
        catch (Exception ex)
        {
            var action = isDismissed ? "dismissing" : "restoring";
            var userMessage = isDismissed
                ? "Failed to dismiss the AI item. Please try again."
                : "Failed to restore the AI item. Please try again.";

            Logger.LogError(ex, "Error {Action} AI analysis item {ItemId} for application {ApplicationId}", action, itemId, applicationId);
            throw new UserFriendlyException(userMessage);
        }
    }

    private static string SetAnalysisItemDismissedState(string analysisJson, string itemId, bool isDismissed)
    {
        if (string.IsNullOrWhiteSpace(analysisJson))
        {
            return analysisJson;
        }

        try
        {
            var analysis = System.Text.Json.JsonSerializer.Deserialize<ApplicationAnalysisResponse>(analysisJson, AiAnalysisReadOptions);
            if (analysis == null)
            {
                return analysisJson;
            }

            UpdateFindingDismissedState(analysis.Errors, itemId, isDismissed);
            UpdateFindingDismissedState(analysis.Warnings, itemId, isDismissed);
            UpdateFindingDismissedState(analysis.Summaries, itemId, isDismissed);
            UpdateFindingDismissedState(analysis.Recommendations, itemId, isDismissed);

            return System.Text.Json.JsonSerializer.Serialize(analysis, AiAnalysisWriteOptions);
        }
        catch (System.Text.Json.JsonException)
        {
            return analysisJson;
        }
    }

    private static void UpdateFindingDismissedState(IEnumerable<ApplicationAnalysisFinding> findings, string itemId, bool isDismissed)
    {
        foreach (var finding in findings)
        {
            if (!string.Equals(finding.Id, itemId, StringComparison.Ordinal))
            {
                continue;
            }

            finding.Dismissed = isDismissed;
            return;
        }
    }

    private static ApplicationAnalysisResponse? ParseAiAnalysisData(string? analysisJson)
    {
        if (string.IsNullOrWhiteSpace(analysisJson))
        {
            return null;
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<ApplicationAnalysisResponse>(analysisJson, AiAnalysisReadOptions);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
