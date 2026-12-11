using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.GrantManager.Forms;
using Unity.GrantManager.GrantApplications;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Unity.GrantManager.ApplicationForms
{
    public interface IApplicationFormAppService : ICrudAppService<
            ApplicationFormDto,
            Guid,
            PagedAndSortedResultRequestDto,
            CreateUpdateApplicationFormDto>
    {
        Task<AddressType> GetElectoralDistrictAddressTypeAsync(Guid id);
        Task<IList<ApplicationFormVersionDto>> GetVersionsAsync(Guid id);
        Task<IList<ApplicationFormVersionDto>> GetPublishedVersionsAsync(Guid id);
        Task PatchOtherConfig(Guid id, OtherConfigDto config);
        Task PatchAiConfig(Guid id, AIConfigDto config);
        Task PatchExternalLinksConfigAsync(Guid id, ExternalLinksConfigDto config);
        Task<decimal?> GetFormPaymentApprovalThresholdByApplicationIdAsync(Guid applicationId);
        Task<bool> GetFormPreventPaymentStatusByApplicationId(Guid applicationId);
        Task<ApplicationFormDetailsDto> GetFormDetailsByApplicationIdAsync(Guid applicationId);
        Task SavePaymentConfiguration(FormPaymentConfigurationDto dto);
        Task<PagedResultDto<ParentFormLookupDto>> GetParentFormLookupAsync(ParentFormLookupRequestDto input);
        Task<ChefsFormRegistrationDto> GetChefsFormRegistrationAsync(string chefsFormId);
        Task<ApplicationFormDto> RestoreAsync(Guid id);
    }
}
