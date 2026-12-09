using Volo.Abp.Reflection;

namespace Unity.Notifications.Permissions;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Critical Code Smell", "S3218:Inner class members should not shadow outer class \"static\" or type members", Justification = "Constants File")]
public static class NotificationsPermissions
{
    public const string GroupName = "Notifications";
    public const string Settings = "SettingManagement.Notifications";

    public static class Email
    {
        public const string Default = "Notifications.Email";

        // Template attachments are not owner-scoped.
        public static class Template
        {
            public const string Default = "Notifications.Email.Template";
        }

        public static class Application
        {
            public const string Default = "Notifications.Email.Application";
            public const string Create = "Notifications.Email.Application.Create";
            public const string Edit = "Notifications.Email.Application.Edit";
            public const string Send = "Notifications.Email.Application.Send";
            public const string Schedule = "Notifications.Email.Application.Schedule";
            public const string DeleteDraft = "Notifications.Email.Application.DeleteDraft";
            public const string CancelScheduled = "Notifications.Email.Application.CancelScheduled";
            public const string SendBulk = "Notifications.Email.Application.SendBulk";
        }

        public static class Applicant
        {
            public const string Default = "Notifications.Email.Applicant";
            public const string Create = "Notifications.Email.Applicant.Create";
            public const string Edit = "Notifications.Email.Applicant.Edit";
            public const string Send = "Notifications.Email.Applicant.Send";
            public const string Schedule = "Notifications.Email.Applicant.Schedule";
            public const string DeleteDraft = "Notifications.Email.Applicant.DeleteDraft";
            public const string CancelScheduled = "Notifications.Email.Applicant.CancelScheduled";
            public const string SendBulk = "Notifications.Email.Applicant.SendBulk";
        }

        public const string NotificationsTab = "Notifications.Form.Tab";
        public const string ScheduleCreate = "Notifications.Form.Email.Schedule.Create";
        public const string ScheduleCancel = "Notifications.Form.Email.Schedule.Cancel";
        public const string ScheduleDelete = "Notifications.Form.Email.Schedule.Delete";
    }

    public static class NotificationList
    {
        public const string Default = "Notifications.NotificationList";
        public const string View = "Notifications.NotificationList.View";
    }

    public static bool IsIndividualSchedulingPermission(string name)
    {
        return name is Email.Application.Schedule or Email.Application.CancelScheduled
            or Email.Applicant.Schedule or Email.Applicant.CancelScheduled;
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(NotificationsPermissions));
    }
}

// Template lookups (template list, names, variables, recipients, template attachments) serve both email
// users and the template editor. Edit Email Templates sits under Tenant Management -> Notifications, not
// under Email, so a template editor may not hold Notifications.Email. Registered in the Web module.
public static class NotificationsPolicies
{
    public const string EmailOrTemplate = "Notifications.Email.EmailOrTemplatePolicy";
}
