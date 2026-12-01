using Microsoft.AspNetCore.Authorization;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.Flex.Domain.ScoresheetInstances;
using Unity.Flex.Domain.Scoresheets;
using Unity.Flex.Reporting.DataGenerators;
using Unity.Modules.Shared.Permissions;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Features;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace Unity.Flex.Reporting
{
    [Authorize(IdentityConsts.ITAdminPolicyName)]
    public class ScoresheetReportingFieldsSyncAppService(IReportingDataGeneratorService<Scoresheet, ScoresheetInstance> reportingFieldsDataGeneratorService,
        IScoresheetInstanceRepository scoresheetInstanceRepository,
        IScoresheetRepository scoresheetRepository,
        ITenantRepository tenantRepository,
        IFeatureChecker featureChecker,
        IUnitOfWorkManager unitOfWorkManager) : ApplicationService, IScoresheetReportingFieldsSyncAppService
    {
        const string ReportingFeatureName = "Unity.Reporting";

        /// <summary>
        /// Generate / Update a scoresheet instance Reporting Data Remotely
        /// </summary>
        /// <param name="scoresheetInstanceId"></param>
        /// <returns></returns>
        /// <exception cref="EntityNotFoundException"></exception>
        private async Task GenerateAnswers(Guid scoresheetInstanceId)
        {
            var scoresheetInstance = await scoresheetInstanceRepository.GetWithAnswersAsync(scoresheetInstanceId) ?? throw new EntityNotFoundException();
            var scoresheet = await scoresheetRepository.GetAsync(scoresheetInstance.ScoresheetId);
            reportingFieldsDataGeneratorService.GenerateAndSet(scoresheet, scoresheetInstance);
        }

        /// <summary>
        /// Sync all the scoresheet reporting data that are missing for all tenants
        /// </summary>
        /// <returns></returns>
        public async Task SyncAnswers(Guid? tenantId)
        {
            // Sync the answers for the current tenant if specified
            if (tenantId.HasValue)
            {
                using (CurrentTenant.Change(tenantId.Value))
                {
                    if (await featureChecker.IsEnabledAsync(ReportingFeatureName))
                    {
                        await SyncAnswersForCurrentTenant();
                    }
                }
                return;
            }

            // Sync the answers for all tenants
            var tenants = await tenantRepository.GetListAsync();

            foreach (var tenant in tenants)
            {
                using (CurrentTenant.Change(tenant.Id))
                {
                    if (await featureChecker.IsEnabledAsync(ReportingFeatureName))
                    {
                        await SyncAnswersForCurrentTenant();
                    }
                }
            }
        }

        /// <summary>
        /// /// Sync the answers for the current tenant
        /// </summary>
        /// <returns></returns>
        private async Task SyncAnswersForCurrentTenant()
        {
            using var uow = unitOfWorkManager.Begin(isTransactional: false);
            var scoresheetInstanceIds = (await scoresheetInstanceRepository
                .GetListAsync())
                .Select(s => s.Id);

            foreach (var scoresheetInstanceId in scoresheetInstanceIds)
            {
                // Generate the Reporting Fields for the worksheet
                await GenerateAnswers(scoresheetInstanceId);
            }
            await uow.CompleteAsync();
        }
    }
}
