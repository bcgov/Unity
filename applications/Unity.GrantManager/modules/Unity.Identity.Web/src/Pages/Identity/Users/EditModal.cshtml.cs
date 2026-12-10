using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Identity;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using Volo.Abp.ObjectExtending;
using Volo.Abp.Validation;

namespace Unity.Identity.Web.Pages.Identity.Users;

public class EditModalModel : IdentityPageModel
{
    [BindProperty]
    public UserInfoViewModel UserInfo { get; set; }

    [BindProperty]
    public AssignedRoleViewModel[] Roles { get; set; }

    public DetailViewModel Detail { get; set; }

    protected IIdentityUserAppService IdentityUserAppService { get; }
    protected IIdentityRoleAppService IdentityRoleAppService { get; }
    protected IUserImportAppService UserImportAppService { get; }

    protected IPermissionChecker PermissionChecker { get; }

    public bool IsEditCurrentUser { get; set; }

    private readonly IDataFilter _dataFilter;
    
    public EditModalModel(IIdentityUserAppService identityUserAppService,
        IPermissionChecker permissionChecker,
        IIdentityRoleAppService identityRoleAppService,
        IUserImportAppService userImportAppService,
        IDataFilter dataFilter)
    {
        IdentityUserAppService = identityUserAppService;
        PermissionChecker = permissionChecker;
        IdentityRoleAppService = identityRoleAppService;
        UserImportAppService = userImportAppService;
        _dataFilter = dataFilter;
    }

    public virtual async Task<IActionResult> OnGetAsync(Guid id)
    {
        var user = await IdentityUserAppService.GetAsync(id);
        UserInfo = ObjectMapper.Map<IdentityUserDto, UserInfoViewModel>(user);
        if (await PermissionChecker.IsGrantedAsync(IdentityPermissions.Users.ManageRoles))
        {
            var assignableRoles = (await IdentityUserAppService.GetAssignableRolesAsync()).Items;
            var currentRoles = (await IdentityUserAppService.GetRolesAsync(id)).Items;

            // Combine assignable and current roles to show all roles user has
            var combinedRoles = assignableRoles
                .Concat(currentRoles)
                .GroupBy(role => role.Id)
                .Select(group => group.First())
                .OrderBy(role => role.Name)
                .ToList();

            Roles = ObjectMapper.Map<IReadOnlyList<IdentityRoleDto>, AssignedRoleViewModel[]>(combinedRoles);

            var currentRoleIds = currentRoles.Select(r => r.Id).ToHashSet();
            var assignableRoleIds = assignableRoles.Select(r => r.Id).ToHashSet();
            foreach (var role in Roles)
            {
                role.IsAssigned = currentRoleIds.Contains(role.Id);
                role.IsAssignable = assignableRoleIds.Contains(role.Id);
            }
        }
        else
        {
            Roles = Array.Empty<AssignedRoleViewModel>();
        }

        IsEditCurrentUser = CurrentUser.Id == id;

        Detail = ObjectMapper.Map<IdentityUserDto, DetailViewModel>(user);

        Detail.CreatedBy = await GetUserNameOrNullAsync(user.CreatorId);
        Detail.ModifiedBy = await GetUserNameOrNullAsync(user.LastModifierId);

        return Page();
    }

    private async Task<string> GetUserNameOrNullAsync(Guid? userId)
    {
        if (!userId.HasValue)
        {
            return null;
        }

        using (_dataFilter.Disable<ISoftDelete>())
        {
            var user = await IdentityUserAppService.GetAsync(userId.Value);
            return user.UserName;
        }
    }

    public virtual async Task<IActionResult> OnPostAsync()
    {
        ValidateModel();

        var roleNames = Roles.Where(r => r.IsAssigned).Select(r => r.Name).ToArray();
        await UserImportAppService.SetUserRolesAsync(UserInfo.Id, roleNames);

        return NoContent();
    }

    public class UserInfoViewModel : ExtensibleObject, IHasConcurrencyStamp
    {
        [HiddenInput]
        public Guid Id { get; set; }

        [HiddenInput]
        public string ConcurrencyStamp { get; set; }

        [ReadOnly(true)]
        [DisableValidation]
        public string UserName { get; set; }

        [ReadOnly(true)]
        public string Name { get; set; }

        [ReadOnly(true)]
        public string Surname { get; set; }

        [ReadOnly(true)]
        [DisableValidation]
        public string Email { get; set; }
    }

    public class AssignedRoleViewModel
    {
        public Guid Id { get; set; }

        [Required]
        [HiddenInput]
        public string Name { get; set; }

        public bool IsAssigned { get; set; }

        public bool IsAssignable { get; set; }
    }

    public class DetailViewModel
    {
        public string CreatedBy { get; set; }
        public DateTime? CreationTime { get; set; }

        public string ModifiedBy { get; set; }
        public DateTime? LastModificationTime { get; set; }
    }
}