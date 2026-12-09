using Unity.GrantManager.Localization;
using Unity.Notifications.Localization;
using Unity.Notifications.Permissions;
using Unity.Reporting.Localization;
using Unity.Reporting.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace Unity.GrantManager.Permissions;

public class GrantManagerPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var grantManagerPermissionsGroup = context.AddGroup(GrantManagerPermissions.GroupName, L("Permission:GrantManagerManagement"));

        grantManagerPermissionsGroup.AddPermission(GrantManagerPermissions.Intakes.Default, L("Permission:GrantManagerManagement.Intakes.Default"));

        var applicationFormPermissions = grantManagerPermissionsGroup.AddPermission(GrantManagerPermissions.ApplicationForms.Default, L("Permission:GrantManagerManagement.ApplicationForms.Default"));
        applicationFormPermissions.AddChild(GrantManagerPermissions.ApplicationForms.UserInterface, L("Permission:GrantManagerManagement.ApplicationForms.UserInterface"));
        applicationFormPermissions.AddChild(GrantManagerPermissions.ApplicationForms.Delete, L("Permission:GrantManagerManagement.ApplicationForms.Delete"));
    }

    public override void PostDefine(IPermissionDefinitionContext context)
    {
        // Move the reporting branch after all modules have defined their permissions, preserving existing grants.
        context.RemoveGroup(ReportingPermissions.GroupName);
        var applicationFormPermissions = context.GetPermissionOrNull(GrantManagerPermissions.ApplicationForms.Default)!;
        var reportingPermissions = applicationFormPermissions.AddChild(
            ReportingPermissions.Configuration.Default,
            LocalizableString.Create<ReportingResource>("Permission:Reporting.Configuration.Default"));

        reportingPermissions.AddChild(ReportingPermissions.Configuration.Update,
            LocalizableString.Create<ReportingResource>("Permission:Reporting.Configuration.Update"));
        reportingPermissions.AddChild(ReportingPermissions.Configuration.Delete,
            LocalizableString.Create<ReportingResource>("Permission:Reporting.Configuration.Delete"));

        // Move notification permissions under the application form permissions to ensure proper hierarchical organization
        var scheduleNotificationsPermissions = applicationFormPermissions.AddChild(
                NotificationsPermissions.Email.NotificationsTab,
                LocalizableString.Create<NotificationsResource>($"Permission:{NotificationsPermissions.Email.NotificationsTab}"));

        scheduleNotificationsPermissions.AddChild(
            NotificationsPermissions.Email.ScheduleCreate,
            LocalizableString.Create<NotificationsResource>($"Permission:{NotificationsPermissions.Email.ScheduleCreate}"));

        scheduleNotificationsPermissions.AddChild(
            NotificationsPermissions.Email.ScheduleCancel,
            LocalizableString.Create<NotificationsResource>($"Permission:{NotificationsPermissions.Email.ScheduleCancel}"));

        scheduleNotificationsPermissions.AddChild(
            NotificationsPermissions.Email.ScheduleDelete,
            LocalizableString.Create<NotificationsResource>($"Permission:{NotificationsPermissions.Email.ScheduleDelete}"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<GrantManagerResource>(name);
    }
}
