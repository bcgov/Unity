using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Unity.Flex.Domain.Services;
using Unity.Flex.WorksheetInstances;
using Unity.GrantManager.Flex;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;

namespace Unity.Flex.Handlers
{
    public class PersistWorksheetInstanceValuesHandler(
        WorksheetsManager worksheetsManager,
        IPermissionChecker permissionChecker,
        ILogger<PersistWorksheetInstanceValuesHandler> logger) : ILocalEventHandler<PersistWorksheetIntanceValuesEto>, ITransientDependency
    {
        public async Task HandleEventAsync(PersistWorksheetIntanceValuesEto eventData)
        {
            // Built-in tabs (Applicant Info, Project Info, ...) send their custom field values along with
            // their own fields. Skip only the custom fields when the user may not edit them, so the rest
            // of the section still saves. Every publisher of this event runs on behalf of a signed-in user.
            var permission = CustomFieldPermissions.GetUpdatePermission(eventData.UiAnchor);
            if (!await permissionChecker.IsGrantedAsync(permission))
            {
                logger.LogWarning(
                    "Custom field values for {UiAnchor} on {CorrelationId} were not saved: permission {Permission} is not granted.",
                    eventData.UiAnchor, eventData.InstanceCorrelationId, permission);
                return;
            }

            await worksheetsManager.PersistWorksheetData(eventData);
        }
    }
}
