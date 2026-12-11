using NSubstitute;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Unity.AI.Domain;
using Unity.AI.Runtime.Prompts;
using Unity.AI.Runtime.Execution;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Unity.GrantManager.AI.Runtime;

public class AIPromptTemplateProviderTests
{
    [Fact]
    public async Task GetRequiredPromptAsync_Should_Delegate_To_Store()
    {
        var store = Substitute.For<IAIPromptTemplateStore>();
        store.GetRequiredPromptAsync(AIPromptTypes.ApplicationAnalysis, "v1", TestContext.Current.CancellationToken).Returns(new AIPromptTemplateSnapshot("v1", "SYSTEM", "USER", "{\"RULES\":\"- rule\"}"));

        var provider = new AIPromptTemplateProvider(store);

        var snapshot = await provider.GetRequiredPromptAsync(AIPromptTypes.ApplicationAnalysis, "v1", TestContext.Current.CancellationToken);

        snapshot.PromptVersion.ShouldBe("v1");
        snapshot.SystemPrompt.ShouldBe("SYSTEM");
        snapshot.UserPrompt.ShouldBe("USER");
        snapshot.MetadataJson.ShouldBe("{\"RULES\":\"- rule\"}");
        await store.Received(1).GetRequiredPromptAsync(AIPromptTypes.ApplicationAnalysis, "v1", TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetRequiredPromptAsync_Should_Return_Prompt_Definition_From_Store()
    {
        var prompt = new AIPrompt(
            Guid.NewGuid(),
            AIPromptTypes.ApplicationAnalysis,
            1,
            "SYSTEM",
            "USER")
        {
            MetadataJson = "{\"operationName\":\"ApplicationAnalysis\",\"promptVersion\":\"v1\",\"inputContractName\":\"ApplicationAnalysisOperationInputDto\",\"outputContractName\":\"ApplicationAnalysisResponse\"}",
            IsActive = true
        };

        var provider = CreateProvider(prompt);

        var snapshot = await provider.GetRequiredPromptAsync(AIPromptTypes.ApplicationAnalysis, "v1", TestContext.Current.CancellationToken);

        snapshot.PromptVersion.ShouldBe("v1");
        snapshot.SystemPrompt.ShouldBe("SYSTEM");
        snapshot.UserPrompt.ShouldBe("USER");
        snapshot.MetadataJson.ShouldNotBeNull();
        snapshot.MetadataJson!.ShouldContain("ApplicationAnalysis");
    }

    [Fact]
    public async Task GetRequiredPromptAsync_Should_Throw_When_Prompt_Is_Missing()
    {
        var provider = CreateProvider();

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => provider.GetRequiredPromptAsync(AIPromptTypes.ApplicationAnalysis, "v1"));

        exception.Message.ShouldContain("ApplicationAnalysis");
    }

    private static AIPromptTemplateProvider CreateProvider(
        AIPrompt? prompt = null)
    {
        var promptRepository = Substitute.For<IRepository<AIPrompt, Guid>>();
        var multiTenantDataFilter = Substitute.For<IDataFilter<IMultiTenant>>();
        multiTenantDataFilter.Disable().Returns(Substitute.For<IDisposable>());

        promptRepository.GetListAsync(Arg.Any<Expression<Func<AIPrompt, bool>>>(), cancellationToken: Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var predicate = callInfo.Arg<Expression<Func<AIPrompt, bool>>>();
                ArgumentNullException.ThrowIfNull(predicate);
                return Task.FromResult(prompt != null && predicate.Compile()(prompt)
                    ? new List<AIPrompt> { prompt }
                    : new List<AIPrompt>());
            });

        var store = new AIPromptTemplateStore(
            promptRepository,
            multiTenantDataFilter,
            Substitute.For<ICurrentTenant>());
        return new AIPromptTemplateProvider(store);
    }
}
