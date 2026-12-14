using System.Threading.Tasks;
using Unity.AI.Generation;
using Unity.AI.Operations;
using Volo.Abp.DependencyInjection;

using Unity.GrantManager.GrantApplications.Automation.BackgroundJobs;

namespace Unity.GrantManager.GrantApplications.Automation.Operations.AttachmentSummary;

public sealed class AttachmentSummaryOperationExecutor(
    IAttachmentSummaryService attachmentSummaryService) : AIGenerationOperationExecutor, ITransientDependency
{
    public override string OperationType => AIGenerationOperations.AttachmentSummary;

    protected override async Task<bool> ExecuteAsync(AIGenerationBackgroundJobArgs args)
    {
        await attachmentSummaryService.GenerateForApplicationAsync(
            args.ApplicationId,
            args.PromptVersion,
            args.AttachmentIds,
            default);

        return true;
    }
}
