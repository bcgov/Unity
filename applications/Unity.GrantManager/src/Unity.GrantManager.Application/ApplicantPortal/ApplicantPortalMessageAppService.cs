using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Unity.GrantManager.Permissions;
using Volo.Abp.Application.Services;

namespace Unity.GrantManager.ApplicantPortal;

[Authorize]
public class ApplicantPortalMessageAppService(ApplicantPortalMessageService messageService)
    : ApplicationService, IApplicantPortalMessageAppService
{
    public virtual Task<MultipleIdentitiesMessageDto> GetMultipleIdentitiesAsync() => messageService.GetAsync();

    [Authorize(UnitySettingManagementPermissions.ApplicantPortal)]
    public virtual Task<MultipleIdentitiesMessageDto> UpdateMultipleIdentitiesAsync(UpdateMultipleIdentitiesMessageDto input) =>
        messageService.UpdateAsync(input);
}
