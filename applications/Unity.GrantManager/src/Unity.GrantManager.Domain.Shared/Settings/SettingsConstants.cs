namespace Unity.GrantManager.Settings
{
    public static class SettingsConstants
    {
        public const string SectorFilterName = "GrantManager.Locality.SectorFilter";
        public const string RegionalDistrictsCacheKey = "RegionalDistrictCache";
        public const string ElectoralDistrictsCacheKey = "ElectoralDistrictCache";
        public const string EconomicRegionsCacheKey = "EconomicRegionCache";
        public const string CommunitiesCacheKey = "CommunitiesCache";
        public const double DefaultLocalityCacheHours = 48;
        public const int IndefiniteRetentionDays = 0;
        public const int DefaultAuditLogRetentionDays = 730;
        public const int DefaultExceptionLogRetentionDays = 90;

        public static class Retention
        {
            public const string CleanupEnabled = "GrantManager.Retention.CleanupEnabled";
            public const string AuditLogRetentionDays = "GrantManager.Retention.AuditLogRetentionDays";
            public const string ExceptionLogRetentionDays = "GrantManager.Retention.ExceptionLogRetentionDays";
        }

        public static class OffHoursAccess
        {
            public const string RecordingEnabled = "GrantManager.OffHoursAccess.RecordingEnabled";
            public const string RegularHoursStart = "GrantManager.OffHoursAccess.RegularHoursStart";
            public const string RegularHoursEnd = "GrantManager.OffHoursAccess.RegularHoursEnd";
            public const string WorkingDays = "GrantManager.OffHoursAccess.WorkingDays";
            public const string WeeklyReportEnabled = "GrantManager.OffHoursAccess.WeeklyReportEnabled";
            public const string ReportDay = "GrantManager.OffHoursAccess.ReportDay";
            public const string ReportTime = "GrantManager.OffHoursAccess.ReportTime";
            public const string ReportRecipients = "GrantManager.OffHoursAccess.ReportRecipients";

            // Maintained by the report worker, not by administrators
            public const string ReportedUntil = "GrantManager.OffHoursAccess.ReportedUntil";
            public const string ReportScheduleChangedAt = "GrantManager.OffHoursAccess.ReportScheduleChangedAt";
        }

        public static class UserEmailSettings
        {
            public const string EmailBlockCommentTagging = "GrantManager.UserEmailSettings.EmailBlockCommentTagging";
            public const string EmailBlockAssigned = "GrantManager.UserEmailSettings.EmailBlockAssigned";
        }

        public static class ApplicantPortal
        {
            public const string UseDefaultMultipleIdentitiesMessage = "GrantManager.ApplicantPortal.MultipleIdentities.UseDefaultMessage";
            public const string MultipleIdentitiesMessageHtml = "GrantManager.ApplicantPortal.MultipleIdentities.MessageHtml";
        }

        public static class UI
        {
            public const string Zones = "GrantManager.UI.Zones";

            public static class Tabs
            {
                public const string Default = "GrantManager.UI.Tabs";
                public const string Submission = "GrantManager.UI.Tabs.Submission";
                public const string Assessment = "GrantManager.UI.Tabs.Assessment";
                public const string Project = "GrantManager.UI.Tabs.Project";
                public const string Applicant = "GrantManager.UI.Tabs.Applicant";
                public const string Payments = "GrantManager.UI.Tabs.Payments";
                public const string FundingAgreement = "GrantManager.UI.Tabs.FundingAgreement";
            }
        }

        public static class BackgroundJobs
        {
            public const string IntakeResync_Expression = "GrantManager.BackgroundJobs.IntakeResync_Expression";
            public const string IntakeResync_NumDaysToCheck = "GrantManager.BackgroundJobs.IntakeResync_NumDaysToCheck";
            public const string DataHealthCheckMonitor_Expression = "GrantManager.BackgroundJobs.DataHealthCheckMonitor_Expression";
            public const string ApplicantTenantMapReconciliation_Expression = "GrantManager.BackgroundJobs.ApplicantTenantMapReconciliation_Expression";
            public const string DateBasedNotificationSchedule_Expression = "GrantManager.BackgroundJobs.DateBasedNotificationSchedule_Expression";
            public const string FiscalYearEndRollover_Expression = "GrantManager.BackgroundJobs.FiscalYearEndRollover_Expression";
            public const string MetabaseMembershipSync_Expression = "GrantManager.BackgroundJobs.MetabaseMembershipSync_Expression";
        }
    }
}