using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Notifications.Logs;
using Unity.Notifications.Teams;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace Unity.GrantManager.Notifications
{
    // This class is responsible for building notification message cards and posting them to the Teams Service.
    [Dependency(ReplaceServices = true)]
    [ExposeServices(typeof(NotificationsAppService), typeof(INotificationsAppService))]
    public class NotificationsAppService(ILogger<NotificationsAppService> logger) : INotificationsAppService, ITransientDependency
    {

        [RemoteService(false)]
        public async Task NotifyChefsEventToTeamsAsync(string factName, string factValue, bool alert = false)
        {
            string? envInfo = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            string activityTitle = "Chefs Submission Event Validation Error";
            string activitySubtitle = "Environment: " + envInfo;
            LogNotificationService LogNotificationService = new();
            LogNotificationService.AddFact(factName, factValue);
            await LogNotificationService.LogFactsToNotificationsAsync(NotificationType.UnityAlert, activityTitle, activitySubtitle);
        }

        [UnitOfWork]
        public async Task PostToNotificationsAsync(string activityTitle, string activitySubtitle, List<Fact> facts)
        {
            string messageCard = LogNotificationService.InitializeMessageCard(activityTitle, activitySubtitle, facts);
            try
            {
                await LogNotificationService.PostToNotificationsChannelAsync(NotificationType.UnityAlert, messageCard);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to post Teams notification to channel");
            }
        }

        public async Task PostToNotificationsAsync(string activityTitle, string activitySubtitle)
        {
            List<Fact> facts = [];
            string messageCard = LogNotificationService.InitializeMessageCard(activityTitle, activitySubtitle, facts);
            try
            {
                await LogNotificationService.PostToNotificationsChannelAsync(NotificationType.UnityAlert, messageCard);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to post Teams notification to channel");
            }
        }

        public async Task PostChefsEventToTeamsAsync(string subscriptionEvent, dynamic form, dynamic chefsFormVersion)
        {
            await LogNotificationService.PostChefsEventToNotificationsAsync(NotificationType.ChefsEvent, subscriptionEvent, form, chefsFormVersion);
        }
    }
}