using System;
using System.Collections.Generic;
using Unity.GrantManager.Localization;
using Unity.Modules.Shared.Constants;
using Unity.Payments.Settings;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Unity.GrantManager.Settings;

public class GrantManagerSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                SettingsConstants.SectorFilterName,
                string.Empty,
                L("Setting:GrantManager.Locality.SectorFilter.DisplayName"),
                L("Setting:GrantManager.Locality.SectorFilter.Description"),
                isVisibleToClients: true,
                isInherited: false,
                isEncrypted: false).WithProviders(TenantSettingValueProvider.ProviderName)
        );

        var tabSettings = new Dictionary<string, bool>
        {
            { SettingsConstants.UI.Tabs.Submission, true },
            { SettingsConstants.UI.Tabs.Assessment, true },
            { SettingsConstants.UI.Tabs.Project, true },
            { SettingsConstants.UI.Tabs.Applicant, true },
            { SettingsConstants.UI.Tabs.Payments, true },
            { SettingsConstants.UI.Tabs.FundingAgreement, true }
        };

        foreach (var setting in tabSettings)
        {
            AddSettingDefinition(context, setting.Key, setting.Value.ToString());
        }

        context.Add(
            new SettingDefinition(
                SettingsConstants.UI.Zones,
                string.Empty,
                L($"Setting:{SettingsConstants.UI.Zones}.DisplayName"),
                L($"Setting:{SettingsConstants.UI.Zones}.Description"),
                isVisibleToClients: false,
                isInherited: false,
                isEncrypted: false)
            .WithProviders(
                TenantSettingValueProvider.ProviderName, 
                FormSettingValueProvider.ProviderName)
        );

        context.Add(
            new SettingDefinition(SettingsConstants.ApplicantPortal.UseDefaultMultipleIdentitiesMessage, "True",
                isVisibleToClients: false, isInherited: false)
                .WithProviders(TenantSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName),
            new SettingDefinition(SettingsConstants.ApplicantPortal.MultipleIdentitiesMessageHtml, string.Empty,
                isVisibleToClients: false, isInherited: false)
                .WithProviders(TenantSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName));

        AddBackgroundJobSettingDefinition(context);

        AddSettingDefinition(context, SettingsConstants.Retention.CleanupEnabled, "True", includeGlobalProvider: true);
        AddSettingDefinition(
            context,
            SettingsConstants.Retention.AuditLogRetentionDays,
            SettingsConstants.DefaultAuditLogRetentionDays.ToString(),
            includeGlobalProvider: true);
        AddSettingDefinition(
            context,
            SettingsConstants.Retention.ExceptionLogRetentionDays,
            SettingsConstants.DefaultExceptionLogRetentionDays.ToString(),
            includeGlobalProvider: true);

        AddOffHoursAccessSettingDefinitions(context);
    }

    private static void AddOffHoursAccessSettingDefinitions(ISettingDefinitionContext context)
    {
        var settings = new Dictionary<string, string>
        {
            { SettingsConstants.OffHoursAccess.RecordingEnabled, bool.TrueString },
            { SettingsConstants.OffHoursAccess.RegularHoursStart, "06:00" },
            { SettingsConstants.OffHoursAccess.RegularHoursEnd, "18:00" },
            { SettingsConstants.OffHoursAccess.WorkingDays, "Monday,Tuesday,Wednesday,Thursday,Friday" },
            { SettingsConstants.OffHoursAccess.WeeklyReportEnabled, bool.TrueString },
            { SettingsConstants.OffHoursAccess.ReportDay, nameof(DayOfWeek.Monday) },
            { SettingsConstants.OffHoursAccess.ReportTime, "08:00" },
            { SettingsConstants.OffHoursAccess.ReportRecipients, BackgroundJobConstants.BackgroundJobEmail },
            { SettingsConstants.OffHoursAccess.ReportedUntil, string.Empty },
            { SettingsConstants.OffHoursAccess.ReportScheduleChangedAt, string.Empty }
        };

        foreach (var (name, defaultValue) in settings)
        {
            // Hidden from clients: every signed-in browser receives client-visible settings
            context.Add(new SettingDefinition(
                    name,
                    defaultValue,
                    L($"Setting:{name}.DisplayName"),
                    L($"Setting:{name}.Description"),
                    isVisibleToClients: false,
                    isInherited: false)
                .WithProviders(DefaultValueSettingValueProvider.ProviderName, GlobalSettingValueProvider.ProviderName));
        }
    }

    private static void AddBackgroundJobSettingDefinition(ISettingDefinitionContext currentContext)
    {
        var backGroundSchedules = new Dictionary<string, string>
        {
            { SettingsConstants.BackgroundJobs.IntakeResync_NumDaysToCheck, "-4" },
             // 23 = 11 pm   So 23 + 8 UTC = 7 also at 19 = 11 am
            { SettingsConstants.BackgroundJobs.IntakeResync_Expression, "0 0 7,19 1/1 * ? *" },
            // 24 = 12 am   So 24 + 8 UTC = 8
            { PaymentSettingsConstants.BackgroundJobs.CasPaymentsReconciliation_ProducerExpression, "0 0 8 1/1 * ? *" },
            // 24 = 1 am   So 24 + 8 UTC = 9
            { PaymentSettingsConstants.BackgroundJobs.CasFinancialNotificationSummary_ProducerExpression, "0 0 9 1/1 * ? *" },
            // Run hourly
            { SettingsConstants.BackgroundJobs.DataHealthCheckMonitor_Expression, "0 0 * 1/1 * ? *" },
            // 2 AM PST = 10 AM UTC
            { SettingsConstants.BackgroundJobs.ApplicantTenantMapReconciliation_Expression, "0 0 10 1/1 * ? *" },
            // 2 AM PST = 10 AM UTC
            { SettingsConstants.BackgroundJobs.DateBasedNotificationSchedule_Expression, "0 0 10 1/1 * ? *" },
            // Midnight January 1st every year (server local time)
            { SettingsConstants.BackgroundJobs.FiscalYearEndRollover_Expression, "0 0 0 1 1 ? *" },
            // Hourly at 2 minutes past: every other scheduled job starts at minute 0
            { SettingsConstants.BackgroundJobs.MetabaseMembershipSync_Expression, "0 2 * 1/1 * ? *" }
        };

        foreach (var setting in backGroundSchedules)
        {
            AddSettingDefinition(currentContext, setting.Key, setting.Value.ToString());
        }

    }

    private static void AddSettingDefinition(
        ISettingDefinitionContext currentContext,
        string settingName,
        string defaultValue = "True",
        bool includeGlobalProvider = false)
    {
        var displayName = L($"Setting:{settingName}.DisplayName");
        var description = L($"Setting:{settingName}.Description");

        var providers = new List<string>
        {
            TenantSettingValueProvider.ProviderName,
            DefaultValueSettingValueProvider.ProviderName
        };
        if (includeGlobalProvider)
        {
            providers.Add(GlobalSettingValueProvider.ProviderName);
        }

        currentContext.Add(
            new SettingDefinition(
                settingName,
                defaultValue,
                displayName,
                description,
                isVisibleToClients: true,
                isInherited: false,
                isEncrypted: false).WithProviders(providers.ToArray())
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<GrantManagerResource>(name);
    }
}
