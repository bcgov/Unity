using Microsoft.AspNetCore.Authorization;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.ApplicantProfile;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Forms;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Integrations.Chefs;
using Unity.GrantManager.Permissions;
using Unity.Payments.Enums;
using Unity.Payments.Permissions;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Encryption;

namespace Unity.GrantManager.ApplicationForms;

[Authorize]
public class ApplicationFormAppService 
    : CrudAppService<
        ApplicationForm,
        ApplicationFormDto,
        Guid,
        PagedAndSortedResultRequestDto,
        CreateUpdateApplicationFormDto>,
      IApplicationFormAppService
{
    private readonly IStringEncryptionService _stringEncryptionService;
    private readonly IApplicationFormVersionAppService _applicationFormVersionAppService;
    private readonly IApplicationFormVersionRepository _applicationFormVersionRepository;
    private readonly IGrantApplicationAppService _applicationService;
    private readonly IFormsApiService _formsApiService;
    private readonly IApplicationFormSubmissionRepository _applicationFormSubmissionRepository;

    public ApplicationFormAppService(
        IRepository<ApplicationForm, Guid> repository,
        IStringEncryptionService stringEncryptionService,
        IApplicationFormVersionAppService applicationFormVersionAppService,
        IApplicationFormVersionRepository applicationFormVersionRepository,
        IGrantApplicationAppService applicationService,
        IFormsApiService formsApiService,
        IApplicationFormSubmissionRepository applicationFormSubmissionRepository)
        : base(repository)
    {
        _stringEncryptionService = stringEncryptionService;
        _applicationFormVersionAppService = applicationFormVersionAppService;
        _applicationFormVersionRepository = applicationFormVersionRepository;
        _applicationService = applicationService;
        _applicationFormSubmissionRepository = applicationFormSubmissionRepository;
        _formsApiService = formsApiService;

        DeletePolicyName = GrantManagerPermissions.ApplicationForms.Delete;
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public override async Task<ApplicationFormDto> CreateAsync(CreateUpdateApplicationFormDto input)
    {
        input.ChefsApplicationFormGuid = input.ChefsApplicationFormGuid?.Trim();
        await EnsureChefsFormNotRegisteredAsync(input.ChefsApplicationFormGuid, excludeFormId: null);

        input.ApiKey = _stringEncryptionService.Encrypt(input.ApiKey);

        // Validate against CHEFS before inserting, so a form ID CHEFS does not recognise
        // (e.g. one from another CHEFS environment) is never saved.
        var chefsForm = await GetValidatedChefsFormAsync(input);
        var applicationFormDto = await base.CreateAsync(input);
        await _applicationFormVersionAppService.InitializePublishedFormVersion(chefsForm, applicationFormDto.Id, initializePublishedOnly: false);

        return applicationFormDto;
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public override async Task<ApplicationFormDto> UpdateAsync(Guid id, CreateUpdateApplicationFormDto input)
    {
        var existingForm = await GetFormForManagementAsync(id);
        input.ChefsApplicationFormGuid = input.ChefsApplicationFormGuid?.Trim();
        input.ApiKey = _stringEncryptionService.Encrypt(input.ApiKey);

        bool hasFormGuidChanged = existingForm.ChefsApplicationFormGuid != input.ChefsApplicationFormGuid;
        bool hasFormApiKeyChanged = existingForm.ApiKey != input.ApiKey;

        if (hasFormGuidChanged || hasFormApiKeyChanged)
        {
            await EnsureChefsFormNotRegisteredAsync(input.ChefsApplicationFormGuid, excludeFormId: id);
            var chefsForm = await GetValidatedChefsFormAsync(input);
            var applicationFormDto = await base.UpdateAsync(id, input);
            await _applicationFormVersionAppService.InitializePublishedFormVersion(chefsForm, id, initializePublishedOnly: false);

            return applicationFormDto;
        }

        return await base.UpdateAsync(id, input);
    }

    /// <summary>
    /// Fetches the form from CHEFS with the given Form ID and (encrypted) API Key and sets
    /// <c>input.ApplicationFormName</c> to the name CHEFS reports. Throws if CHEFS cannot be
    /// reached or does not recognise the Form ID / API Key; nothing is persisted here.
    /// </summary>
    private async Task<JObject> GetValidatedChefsFormAsync(CreateUpdateApplicationFormDto input)
    {
        if (string.IsNullOrWhiteSpace(input.ChefsApplicationFormGuid) || string.IsNullOrWhiteSpace(input.ApiKey))
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.ChefsFormInitializationFailed);
        }

        JObject form;
        try
        {
            form = await _formsApiService.GetForm(
                Guid.Parse(input.ChefsApplicationFormGuid),
                input.ChefsApplicationFormGuid,
                input.ApiKey);
        }
        catch (Exception ex)
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.ChefsFormInitializationFailed, innerException: ex);
        }

        // CHEFS answers a rejected Form ID / API Key with an error body that has no form name.
        var formName = form?.SelectToken("name")?.ToString();
        if (form == null || string.IsNullOrWhiteSpace(formName))
        {
            throw new BusinessException(GrantManagerDomainErrorCodes.ChefsFormInitializationFailed);
        }

        input.ApplicationFormName = formName;
        return form;
    }

    /// <summary>
    /// A CHEFS form may be linked to only one Unity form, deleted or not: the CHEFS webhook
    /// routes every submission to the oldest form with that CHEFS Form ID, so a second link
    /// silently loses them all to it. A deleted form must be restored instead.
    /// </summary>
    private async Task EnsureChefsFormNotRegisteredAsync(string? chefsFormGuid, Guid? excludeFormId)
    {
        var existingForm = await FindRegisteredFormAsync(chefsFormGuid, excludeFormId);
        if (existingForm == null)
        {
            return;
        }

        var errorCode = existingForm.IsHiddenFromList
            ? GrantManagerDomainErrorCodes.ChefsFormBelongsToDeletedForm
            : GrantManagerDomainErrorCodes.ChefsFormAlreadyRegistered;

        throw new BusinessException(errorCode)
            .WithData("ChefsFormId", chefsFormGuid!)
            .WithData("ApplicationFormName", existingForm.ApplicationFormName ?? string.Empty);
    }

    /// <summary>
    /// Finds the form a CHEFS Form ID is linked to, preferring a visible form; among deleted
    /// forms, the oldest one, which is the one the CHEFS webhook routes submissions to.
    /// </summary>
    private async Task<ApplicationForm?> FindRegisteredFormAsync(string? chefsFormGuid, Guid? excludeFormId)
    {
        if (string.IsNullOrWhiteSpace(chefsFormGuid))
        {
            return null;
        }

        var normalizedGuid = chefsFormGuid.Trim().ToLower();
        var query = (await Repository.GetQueryableAsync())
            .Where(s => s.ChefsApplicationFormGuid != null
                && s.ChefsApplicationFormGuid.ToLower() == normalizedGuid
                && (excludeFormId == null || s.Id != excludeFormId))
            .OrderBy(s => s.IsHiddenFromList)
            .ThenBy(s => s.CreationTime);

        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public virtual async Task<ChefsFormRegistrationDto> GetChefsFormRegistrationAsync(string chefsFormId)
    {
        var existingForm = await FindRegisteredFormAsync(chefsFormId, excludeFormId: null);

        return new ChefsFormRegistrationDto
        {
            ApplicationFormId = existingForm?.Id,
            ApplicationFormName = existingForm?.ApplicationFormName,
            IsDeleted = existingForm?.IsHiddenFromList ?? false
        };
    }

    /// <summary>
    /// Returns a deleted form to the Forms list, unchanged. Offered when someone tries to
    /// create a form for a CHEFS Form ID that a deleted form already uses.
    /// </summary>
    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public virtual async Task<ApplicationFormDto> RestoreAsync(Guid id)
    {
        var form = await Repository.GetAsync(id);
        if (form.IsHiddenFromList)
        {
            var visibleForm = await FindRegisteredFormAsync(form.ChefsApplicationFormGuid, excludeFormId: id);
            if (visibleForm is { IsHiddenFromList: false })
            {
                throw new BusinessException(GrantManagerDomainErrorCodes.ChefsFormAlreadyRegistered)
                    .WithData("ChefsFormId", form.ChefsApplicationFormGuid!)
                    .WithData("ApplicationFormName", visibleForm.ApplicationFormName ?? string.Empty);
            }

            form.RestoreToList();
            await Repository.UpdateAsync(form, autoSave: true);
        }

        return await GetAsync(id);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public override async Task<ApplicationFormDto> GetAsync(Guid id)
    {
        var dto = await base.GetAsync(id);
        dto.ApiKey = _stringEncryptionService.Decrypt(dto.ApiKey);
        dto.ApiToken = _stringEncryptionService.Decrypt(dto.ApiToken);

        var form = await Repository.GetAsync(id);
        dto.ExternalLinks = form.ExternalLinksConfig.Links.Select(MapToExternalLinkConfigDto).ToList();
        dto.ApplicantMessage = form.ExternalLinksConfig.ApplicantMessage;

        return dto;
    }

    [Authorize]
    public async Task<AddressType> GetElectoralDistrictAddressTypeAsync(Guid id)
    {
        var applicationFormDto = await base.GetAsync(id);
        return applicationFormDto?.ElectoralDistrictAddressType ?? ApplicationForm.GetDefaultElectoralDistrictAddressType();
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task<IList<ApplicationFormVersionDto>> GetPublishedVersionsAsync(Guid id)
    {
        var queryableFormVersions = await _applicationFormVersionRepository.GetQueryableAsync();
        var formVersions = queryableFormVersions
            .Where(c => c.ApplicationFormId == id && c.Published)
            .OrderByDescending(s => s.Version)
            .ToList();

        return ObjectMapper.Map<List<ApplicationFormVersion>, List<ApplicationFormVersionDto>>(formVersions);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task<IList<ApplicationFormVersionDto>> GetVersionsAsync(Guid id)
    {
        var queryableFormVersions = await _applicationFormVersionRepository.GetQueryableAsync();
        var formVersions = queryableFormVersions
            .Where(c => c.ApplicationFormId == id)
            .OrderByDescending(s => s.Version)
            .ToList();

        return ObjectMapper.Map<List<ApplicationFormVersion>, List<ApplicationFormVersionDto>>(formVersions);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task SaveApplicationFormScoresheet(FormScoresheetDto dto)
    {
        var appForm = await GetFormForManagementAsync(dto.ApplicationFormId);
        appForm.ScoresheetId = dto.ScoresheetId;
        await Repository.UpdateAsync(appForm);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task PatchOtherConfig(Guid id, OtherConfigDto config)
    {
        var form = await GetFormForManagementAsync(id);
        form.IsDirectApproval = config.IsDirectApproval;
        form.ElectoralDistrictAddressType = config.ElectoralDistrictAddressType;
        form.Prefix = config.Prefix;
        form.SuffixType = config.SuffixType;
        await Repository.UpdateAsync(form);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task PatchAiConfig(Guid id, AIConfigDto config)
    {
        var form = await GetFormForManagementAsync(id);
        form.AutomaticallyGenerateAIAnalysis = config.AutomaticallyGenerateAIAnalysis;
        form.ManuallyInitiateAIAnalysis = config.ManuallyInitiateAIAnalysis;
        await Repository.UpdateAsync(form);
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Default)]
    public async Task PatchExternalLinksConfigAsync(Guid id, ExternalLinksConfigDto config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var form = await GetFormForManagementAsync(id);

        var renewalLink = config.RenewalLink is null ? null : MapToExternalLink(config.RenewalLink);
        var relatedLinks = (config.RelatedLinks ?? []).Select(MapToExternalLink).ToList();

        form.SetExternalLinks(renewalLink, relatedLinks, config.ApplicantMessage);

        await Repository.UpdateAsync(form);
    }

    private static ExternalLink MapToExternalLink(ExternalLinkConfigDto dto) => new()
    {
        Uri = dto.Uri,
        Title = dto.Title,
        Description = dto.Description,
        Published = dto.Published,
        ExternalLinkType = dto.ExternalLinkType,
        Order = dto.Order
    };

    private static ExternalLinkConfigDto MapToExternalLinkConfigDto(ExternalLink link) => new()
    {
        Uri = link.Uri,
        Title = link.Title,
        Description = link.Description,
        Published = link.Published,
        ExternalLinkType = link.ExternalLinkType,
        Order = link.Order
    };

    [Authorize(PaymentsPermissions.Payments.EditFormPaymentConfiguration)]
    public async Task<bool> GetFormPreventPaymentStatusByApplicationId(Guid applicationId)
    {
        var grantApplicationDto = await _applicationService.GetAsync(applicationId);
        var formId = grantApplicationDto.ApplicationForm.Id;
        var appForm = await Repository.GetAsync(formId);
        return appForm.PreventPayment;
    }

    [Authorize(PaymentsPermissions.Payments.EditFormPaymentConfiguration)]
    public async Task SavePaymentConfiguration(FormPaymentConfigurationDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var appForm = await GetFormForManagementAsync(dto.ApplicationFormId);
        var parentForm = dto.ParentFormId.HasValue
            ? await Repository.FindAsync(dto.ParentFormId.Value)
            : null;
        parentForm?.EnsureCanBeAssignedAsParent(appForm.ParentFormId);

        if (dto.Payable)
        {
            if (!dto.FormHierarchy.HasValue || dto.FormHierarchy == FormHierarchyType.None)
            {
                throw new BusinessException(GrantManagerDomainErrorCodes.PayableFormRequiresHierarchy);
            }

            if (dto.FormHierarchy == FormHierarchyType.Child)
            {
                if (!dto.ParentFormId.HasValue)
                {
                    throw new BusinessException(GrantManagerDomainErrorCodes.ChildFormRequiresParentForm);
                }

                if (dto.ParentFormId.Value == appForm.Id)
                {
                    throw new BusinessException(GrantManagerDomainErrorCodes.ChildFormCannotReferenceSelf);
                }

                if (parentForm == null)
                {
                    throw new BusinessException(GrantManagerDomainErrorCodes.ChildFormRequiresParentForm);
                }
            }
        }

        appForm.AccountCodingId = dto.AccountCodingId;
        appForm.Payable = dto.Payable;
        appForm.PreventPayment = dto.PreventPayment;
        appForm.PaymentApprovalThreshold = dto.PaymentApprovalThreshold;
        appForm.FormHierarchy = dto.FormHierarchy;
        appForm.ParentFormId = dto.ParentFormId;
        var resolvedDefaultPaymentGroup = dto.DefaultPaymentGroup ?? PaymentGroup.EFT;
        appForm.DefaultPaymentGroup = dto.Payable ? (int?)resolvedDefaultPaymentGroup : null;
        await Repository.UpdateAsync(appForm);
    }

    [Authorize(PaymentsPermissions.Payments.EditFormPaymentConfiguration)]
    public async Task<PagedResultDto<ParentFormLookupDto>> GetParentFormLookupAsync(ParentFormLookupRequestDto input)
    {
        input ??= new ParentFormLookupRequestDto();

        var maxResultCount = input.MaxResultCount > 0 ? input.MaxResultCount : 20;
        var skipCount = input.SkipCount > 0 ? input.SkipCount : 0;
        var normalizedFilter = string.IsNullOrWhiteSpace(input.Filter) ? null : input.Filter.Trim();

        var formsQueryable = await Repository.GetQueryableAsync();
        var query = formsQueryable.Where(x => !x.IsHiddenFromList);

        if (input.ExcludeFormId.HasValue)
        {
            query = query.Where(x => x.Id != input.ExcludeFormId.Value);
        }

        if (!string.IsNullOrWhiteSpace(normalizedFilter))
        {
            var loweredFilter = normalizedFilter.ToLowerInvariant();
#pragma warning disable CA1862 // Use the 'StringComparison' method overloads to perform case-insensitive string comparisons
                               // Need to suppress this because EF Core does not support StringComparison
            query = query.Where(x =>
                (x.ApplicationFormName != null &&
                 x.ApplicationFormName.ToLower().Contains(loweredFilter)) ||
                (x.Category != null &&
                 x.Category.ToLower().Contains(loweredFilter)));
#pragma warning restore CA1862 // Use the 'StringComparison' method overloads to perform case-insensitive string comparisons
        }

        var totalCount = await AsyncExecuter.CountAsync(query);

        var items = await AsyncExecuter.ToListAsync(
            query
                .OrderBy(x => x.ApplicationFormName)
                .Skip(skipCount)
                .Take(maxResultCount)
        );

        var results = items.Select(x => new ParentFormLookupDto
        {
            ApplicationFormId = x.Id,
            ApplicationFormName = x.ApplicationFormName ?? string.Empty,
            Category = x.Category
        }).ToList();

        return new PagedResultDto<ParentFormLookupDto>(totalCount, results);
    }

    public async Task<decimal?> GetFormPaymentApprovalThresholdByApplicationIdAsync(Guid applicationId)
    {
        var application = await _applicationService.GetAsync(applicationId);
        var formId = application.ApplicationForm.Id;
        var appForm = await Repository.GetAsync(formId);
        return appForm.PaymentApprovalThreshold;
    }

    public async Task<ApplicationFormDetailsDto> GetFormDetailsByApplicationIdAsync(Guid applicationId)
    {
        var formDetails = await _applicationFormSubmissionRepository.GetFormDetailsByApplicationIdAsync(applicationId);
        
        return new ApplicationFormDetailsDto
        {
            ApplicationId = formDetails.ApplicationId,
            ApplicationFormId = formDetails.ApplicationFormId,
            ApplicationFormName = formDetails.ApplicationFormName,
            ApplicationFormDescription = formDetails.ApplicationFormDescription,
            ApplicationFormCategory = formDetails.ApplicationFormCategory,
            ApplicationFormVersionId = formDetails.ApplicationFormVersionId,
            ApplicationFormVersion = formDetails.ApplicationFormVersion
        };
    }

    protected override async Task<IQueryable<ApplicationForm>> CreateFilteredQueryAsync(PagedAndSortedResultRequestDto input)
    {
        var query = await base.CreateFilteredQueryAsync(input);
        return query.Where(form => !form.IsHiddenFromList);
    }

    private async Task<ApplicationForm> GetFormForManagementAsync(Guid id)
    {
        var form = await Repository.GetAsync(id);
        if (form.IsHiddenFromList)
        {
            throw new EntityNotFoundException(typeof(ApplicationForm), id);
        }

        return form;
    }

    [Authorize(GrantManagerPermissions.ApplicationForms.Delete)]
    public override async Task DeleteAsync(Guid id)
    {
        await CheckDeletePolicyAsync();
        var form = await Repository.GetAsync(id);
        if (form.IsHiddenFromList)
        {
            return;
        }

        form.HideFromList();
        await Repository.UpdateAsync(form);
    }
}
