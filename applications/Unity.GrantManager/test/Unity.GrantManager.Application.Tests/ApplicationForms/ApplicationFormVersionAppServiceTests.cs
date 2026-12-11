using NSubstitute;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.AI;
using Unity.AI.Features;
using Unity.AI.Localization;
using Unity.AI.Settings;
using Microsoft.Extensions.Localization;
using Unity.AI.Generation;
using Unity.AI.Operations;
using Unity.AI.Requests;
using Unity.AI.Responses;
using Unity.Flex.Domain.Worksheets;
using Unity.Flex.Worksheets;
using Unity.Flex.Domain.Scoresheets;
using Unity.GrantManager.ApplicationForms;
using Unity.GrantManager.ApplicationForms.Mapping;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Forms;
using Unity.GrantManager.Intakes;
using Unity.GrantManager.Intakes.Mapping;
using Unity.GrantManager.Integrations.Chefs;
using Unity.Modules.Shared.Features;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Features;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.GrantManager.ApplicationForms;

public class ApplicationFormVersionAppServiceTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
{
    [Fact]
    public async Task GenerateMappingAsync_Should_Submit_Form_Mapping_Generation()
    {
        var formVersionId = Guid.NewGuid();
        var repository = Substitute.For<IRepository<ApplicationFormVersion, Guid>>();
        var formVersion = new ApplicationFormVersion
        {
            ApplicationFormId = Guid.NewGuid()
        };
        repository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);

        var generationService = Substitute.For<IAIGenerationAppService>();
        var service = CreateService(repository, generationService);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var result = await service.GenerateMappingAsync(formVersionId);

        result.ApplicationFormVersionId.ShouldBe(formVersionId);
        await generationService.Received(1).SubmitAsync(
            AIGenerationOperations.FormMapping,
            Arg.Is<AIGenerationSubmissionDto>(request =>
                request != null
                && request.ApplicationId == formVersion.ApplicationFormId
                && request.ApplicationFormVersionId == formVersionId));
    }

    [Fact]
    public async Task GenerateMappingAsync_Should_Reject_When_Review_Is_Active()
    {
        var formVersionId = Guid.NewGuid();
        var repository = Substitute.For<IRepository<ApplicationFormVersion, Guid>>();
        repository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(new ApplicationFormVersion { ApplicationFormId = Guid.NewGuid() });
        var generationService = Substitute.For<IAIGenerationAppService>();
        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormMapping, formVersionId)
            .Returns(new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormMapping, formVersionId));
        var service = CreateService(repository, generationService, generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await Should.ThrowAsync<Volo.Abp.BusinessException>(() => service.GenerateMappingAsync(formVersionId));
        await generationService.DidNotReceive().SubmitAsync(Arg.Any<string>(), Arg.Any<AIGenerationSubmissionDto>());
    }

    [Fact]
    public void FormMappingPromptData_Should_UseEmptyObject_When_NoExistingMappingIsAvailable()
    {
        var promptData = FormMappingPromptDataBuilder.Build(new ApplicationFormMappingReadModelDto());

        promptData.GetProperty("existingMapping").GetRawText().ShouldBe("{}");
    }

    [Fact]
    public void FormMappingPromptData_Should_Include_Linked_Worksheet_Fields()
    {
        var promptData = FormMappingPromptDataBuilder.Build(new ApplicationFormMappingReadModelDto
        {
            Worksheets =
            [
                new WorksheetMappingFieldsDto
                {
                    WorksheetName = "Project details",
                    Fields =
                    [
                        new MappingFieldDto
                        {
                            Name = "custom_project_name",
                            Label = "Project name",
                            Type = "String",
                            IsCustom = true
                        }
                    ]
                }
            ]
        });

        promptData.GetProperty("unityData")
            .GetProperty("customFields")[0]
            .GetProperty("Fields")[0]
            .GetProperty("Name")
            .GetString()
            .ShouldBe("custom_project_name");
    }

    [Fact]
    public async Task GetPendingAiWorksheetAsync_Should_Return_Unpublished_Worksheet_Fields()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion
        {
            ApplicationFormId = formId
        };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(worksheet);
        var reviewRepository = CreateActiveWorksheetReviewRepository(formVersionId);

        var service = CreateService(
            Substitute.For<IRepository<ApplicationFormVersion, Guid>>(),
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository,
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var result = await service.GetPendingAiWorksheetAsync(formVersionId);

        result.ShouldNotBeNull();
        result!.SessionId.ShouldBe(worksheet.Id);
        result.Fields.Single().Label.ShouldBe("Project Name");
        result.Fields.Single().Selected.ShouldBeTrue();
    }

    [Fact]
    public async Task DiscardAiWorksheetSuggestionsAsync_Should_Not_Delete_Published_Containers()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion { ApplicationFormId = formId };
        var publishedSuggestion = BuildAiWorksheet(formId, formVersionId, published: true);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(publishedSuggestion);

        var service = CreateService(
            Substitute.For<IRepository<ApplicationFormVersion, Guid>>(),
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await service.DiscardAiWorksheetSuggestionsAsync(formVersionId);

        await worksheetRepository.DidNotReceive().DeleteAsync(Arg.Any<Worksheet>(), Arg.Any<bool>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ResetAiFlowAsync_Should_UnlinkAndDelete_PublishedWorksheetForTheCurrentForm()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion { ApplicationFormId = formId };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: true);
        var worksheetReview = new GenerationReview(
            Guid.NewGuid(),
            AIGenerationOperations.FormWorksheet,
            formVersionId);
        worksheetReview.SetReviewData(JsonSerializer.Serialize(new FormWorksheetReviewPayload
        {
            DraftWorksheetIds = [worksheet.Id]
        }));

        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var repository = Substitute.For<IRepository<ApplicationFormVersion, Guid>>();
        repository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(worksheet);
        worksheetRepository.FindAsync(worksheet.Id, cancellationToken: TestContext.Current.CancellationToken).Returns(worksheet);
        var worksheetLinkRepository = Substitute.For<Unity.Flex.Domain.WorksheetLinks.IWorksheetLinkRepository>();
        var link = new Unity.Flex.Domain.WorksheetLinks.WorksheetLink(
            Guid.NewGuid(), worksheet.Id, formVersionId, Unity.Modules.Shared.Correlation.CorrelationConsts.FormVersion, string.Empty);
        worksheetLinkRepository.GetListByWorksheetAsync(worksheet.Id, Unity.Modules.Shared.Correlation.CorrelationConsts.FormVersion)
            .Returns([link]);
        var worksheetInstanceRepository = Substitute.For<Unity.Flex.Domain.WorksheetInstances.IWorksheetInstanceRepository>();
        worksheetInstanceRepository.AnyByWorksheetAndFormVersionAsync(worksheet.Id, formVersionId).Returns(false);
        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        reviewRepository.GetListByOperationAndFormVersionAsync(AIGenerationOperations.FormMapping, formVersionId)
            .Returns([]);
        reviewRepository.GetListByOperationAndFormVersionAsync(AIGenerationOperations.FormWorksheet, formVersionId)
            .Returns([worksheetReview]);

        var service = CreateService(
            repository,
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository,
            generationReviewRepository: reviewRepository,
            worksheetLinkRepository: worksheetLinkRepository,
            worksheetInstanceRepository: worksheetInstanceRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await service.ResetAiFlowAsync(formVersionId);

        await worksheetLinkRepository.Received(1).DeleteAsync(link, true, TestContext.Current.CancellationToken);
        await worksheetRepository.Received(1).DeleteAsync(worksheet, true, TestContext.Current.CancellationToken);
        formVersion.SubmissionHeaderMapping.ShouldBe("{}");
    }

    [Fact]
    public async Task ResetAiFlowAsync_Should_Delete_Draft_From_Discarded_Worksheet_Review()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion { ApplicationFormId = formId };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false);
        var worksheetReview = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormWorksheet, formVersionId);
        worksheetReview.SetReviewData(JsonSerializer.Serialize(new FormWorksheetReviewPayload
        {
            DraftWorksheetIds = [worksheet.Id]
        }));
        worksheetReview.Discard();

        var repository = Substitute.For<IRepository<ApplicationFormVersion, Guid>>();
        repository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns((Worksheet?)null);
        worksheetRepository.FindAsync(worksheet.Id, cancellationToken: TestContext.Current.CancellationToken).Returns(worksheet);
        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        reviewRepository.GetListByOperationAndFormVersionAsync(AIGenerationOperations.FormMapping, formVersionId).Returns([]);
        reviewRepository.GetListByOperationAndFormVersionAsync(AIGenerationOperations.FormWorksheet, formVersionId).Returns([worksheetReview]);

        var service = CreateService(repository, Substitute.For<IAIGenerationAppService>(), formVersionRepository, worksheetRepository,
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await service.ResetAiFlowAsync(formVersionId);

        await worksheetRepository.Received(1).DeleteAsync(worksheet, true, TestContext.Current.CancellationToken);
        await reviewRepository.Received(1).DeleteManyAsync(Arg.Is<IEnumerable<GenerationReview>>(reviews => reviews.Single() == worksheetReview), true, TestContext.Current.CancellationToken);
        formVersion.SubmissionHeaderMapping.ShouldBe("{}");
    }

    [Fact]
    public async Task GetMappingReviewAsync_Should_Show_Publish_And_Assign_For_Draft_From_Discarded_Worksheet_Review()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false);
        var mappingReview = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormMapping, formVersionId);
        mappingReview.Complete();
        var worksheetReview = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormWorksheet, formVersionId);
        worksheetReview.SetReviewData(JsonSerializer.Serialize(new FormWorksheetReviewPayload
        {
            DraftWorksheetIds = [worksheet.Id]
        }));
        worksheetReview.Discard();

        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.FindAsync(worksheet.Id, cancellationToken: TestContext.Current.CancellationToken).Returns(worksheet);
        var worksheetLinkRepository = Substitute.For<Unity.Flex.Domain.WorksheetLinks.IWorksheetLinkRepository>();
        worksheetLinkRepository.GetListByCorrelationAsync(formVersionId, Unity.Modules.Shared.Correlation.CorrelationConsts.FormVersion).Returns([]);
        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormMapping, formVersionId).Returns(mappingReview);
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormWorksheet, formVersionId).Returns(worksheetReview);

        var service = CreateService(Substitute.For<IRepository<ApplicationFormVersion, Guid>>(), Substitute.For<IAIGenerationAppService>(),
            worksheetRepository: worksheetRepository, generationReviewRepository: reviewRepository, worksheetLinkRepository: worksheetLinkRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var result = await service.GetMappingReviewAsync(formVersionId);

        result.WorkflowState.ShouldBe(FormGenerationWorkflowState.PublishAndAssignWorksheets);
        result.WorkflowAction.ShouldBe(FormGenerationWorkflowAction.PublishAndAssignWorksheets);
        result.ActionEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task GetMappingReviewAsync_Should_Skip_Final_Mapping_When_No_Draft_Was_Created()
    {
        var formVersionId = Guid.NewGuid();
        var mappingReview = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormMapping, formVersionId);
        mappingReview.Complete();
        var worksheetReview = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormWorksheet, formVersionId);
        worksheetReview.SetReviewData(JsonSerializer.Serialize(new FormWorksheetReviewPayload()));
        worksheetReview.Discard();

        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormMapping, formVersionId).Returns(mappingReview);
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormWorksheet, formVersionId).Returns(worksheetReview);

        var service = CreateService(Substitute.For<IRepository<ApplicationFormVersion, Guid>>(), Substitute.For<IAIGenerationAppService>(),
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var result = await service.GetMappingReviewAsync(formVersionId);

        result.WorkflowState.ShouldBe(FormGenerationWorkflowState.Completed);
        result.CanGenerateFinalMapping.ShouldBeFalse();
    }

    [Fact]
    public async Task CreateAiWorksheetDraftAsync_Should_Create_Unlinked_Unpublished_Draft_And_Keep_Remaining_Suggestions()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion
        {
            ApplicationFormId = formId
        };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false, fieldCount: 2);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(worksheet);
        var customFieldRepository = Substitute.For<IRepository<CustomField, Guid>>();
        var reviewRepository = CreateActiveWorksheetReviewRepository(formVersionId);
        Worksheet? createdDraft = null;
        worksheetRepository.InsertAsync(Arg.Do<Worksheet>(worksheet => createdDraft = worksheet), true, TestContext.Current.CancellationToken).Returns(Task.FromResult<Worksheet>(null!));

        var service = CreateService(
            Substitute.For<IRepository<ApplicationFormVersion, Guid>>(),
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository,
            customFieldRepository,
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var selectedFieldId = worksheet.Sections.Single().Fields.First().Id;
        var remainingFieldId = worksheet.Sections.Single().Fields.Last().Id;
        worksheet.Sections.Single().Fields.First().SetDefinition(JsonSerializer.Serialize("""{"required":true}"""));
        await service.CreateAiWorksheetDraftAsync(formVersionId, new CreateAiWorksheetDraftDto
        {
            SessionId = worksheet.Id,
            Title = "Risk Review",
            SelectedFieldIds = [selectedFieldId]
        });

        createdDraft.ShouldNotBeNull();
        createdDraft!.Name.ShouldBe("ai-riskreview-v1");
        createdDraft.Title.ShouldBe("Risk Review");
        createdDraft.Published.ShouldBeFalse();
        createdDraft.Links.ShouldBeEmpty();
        createdDraft.Sections.Single().Fields.Single().Key.ShouldBe("Field0");
        createdDraft.Sections.Single().Fields.Single().Label.ShouldBe("Project Name");
        createdDraft.Sections.Single().Fields.Single().Definition.ShouldBe("""{"required":true}""");
        worksheet.Published.ShouldBeFalse();
        worksheet.Sections.Single().Fields.Select(field => field.Id).ShouldBe([remainingFieldId]);
        await customFieldRepository.Received(1).DeleteAsync(selectedFieldId, cancellationToken: TestContext.Current.CancellationToken);
        await worksheetRepository.Received(1).UpdateAsync(worksheet, true, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CreateAiWorksheetDraftAsync_Should_Number_Internal_Name_And_Delete_Empty_Suggestions()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion
        {
            ApplicationFormId = formId
        };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false, fieldCount: 2);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(worksheet);
        var customFieldRepository = Substitute.For<IRepository<CustomField, Guid>>();
        var reviewRepository = CreateActiveWorksheetReviewRepository(formVersionId);
        Worksheet? createdDraft = null;
        worksheetRepository.GetByNameAsync("ai-riskreview-v1", false).Returns(new Worksheet(Guid.NewGuid(), "ai-riskreview-v1", "Existing"));
        worksheetRepository.GetByNameAsync("ai-riskreview-v2", false).Returns((Worksheet?)null);
        worksheetRepository.InsertAsync(Arg.Do<Worksheet>(worksheet => createdDraft = worksheet), true, TestContext.Current.CancellationToken).Returns(Task.FromResult<Worksheet>(null!));

        var service = CreateService(
            Substitute.For<IRepository<ApplicationFormVersion, Guid>>(),
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository,
            customFieldRepository,
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await service.CreateAiWorksheetDraftAsync(formVersionId, new CreateAiWorksheetDraftDto
        {
            SessionId = worksheet.Id,
            Title = "Risk Review",
            SelectedFieldIds = worksheet.Sections.Single().Fields.Select(field => field.Id).ToList()
        });

        createdDraft!.Name.ShouldBe("ai-riskreview-v2");
        createdDraft.Published.ShouldBeFalse();
        await customFieldRepository.Received(2).DeleteAsync(Arg.Any<Guid>(), cancellationToken: TestContext.Current.CancellationToken);
        await worksheetRepository.Received(1).DeleteAsync(worksheet, true, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DiscardAiScoresheetSuggestionsAsync_Should_Preserve_Scoresheet_With_Instances()
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(new ApplicationFormVersion { ApplicationFormId = formId });
        var scoresheet = new Scoresheet(Guid.NewGuid(), "AI Scoresheet", AiScoresheetSuggestionName.Build(formVersionId));
        scoresheet.Instances.Add(new Unity.Flex.Domain.ScoresheetInstances.ScoresheetInstance(Guid.NewGuid(), scoresheet.Id, Guid.NewGuid(), "FormVersion"));
        var scoresheetRepository = Substitute.For<IScoresheetRepository>();
        scoresheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(scoresheet);
        var reviewRepository = Substitute.For<IGenerationReviewRepository>();
        var scoresheetInstanceRepository = Substitute.For<Unity.Flex.Domain.ScoresheetInstances.IScoresheetInstanceRepository>();
        scoresheetInstanceRepository.AnyByScoresheetAsync(scoresheet.Id).Returns(true);
        var review = new GenerationReview(Guid.NewGuid(), AIGenerationOperations.FormScoresheet, formVersionId);
        reviewRepository.FindLatestByOperationAndFormVersionAsync(AIGenerationOperations.FormScoresheet, formVersionId).Returns(review);

        var service = CreateService(Substitute.For<IRepository<ApplicationFormVersion, Guid>>(), Substitute.For<IAIGenerationAppService>(), formVersionRepository, scoresheetRepository: scoresheetRepository, generationReviewRepository: reviewRepository, scoresheetInstanceRepository: scoresheetInstanceRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        await Should.ThrowAsync<Volo.Abp.BusinessException>(() => service.DiscardAiScoresheetSuggestionsAsync(formVersionId));
        await scoresheetRepository.DidNotReceive().DeleteAsync(Arg.Any<Scoresheet>(), Arg.Any<bool>(), TestContext.Current.CancellationToken);
    }
    [Theory]
    [InlineData(GenerationReviewStatus.Completed)]
    [InlineData(GenerationReviewStatus.Discarded)]
    public async Task GetPendingAiWorksheetAsync_Should_Return_Null_When_Review_Is_Not_Active(GenerationReviewStatus status)
    {
        var formVersionId = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var formVersion = new ApplicationFormVersion { ApplicationFormId = formId };
        var worksheet = BuildAiWorksheet(formId, formVersionId, published: false);
        var formVersionRepository = Substitute.For<IApplicationFormVersionRepository>();
        formVersionRepository.GetAsync(formVersionId, cancellationToken: TestContext.Current.CancellationToken).Returns(formVersion);
        var worksheetRepository = Substitute.For<IWorksheetRepository>();
        worksheetRepository.GetByNameAsync(Arg.Any<string>(), true).Returns(worksheet);
        var reviewRepository = CreateActiveWorksheetReviewRepository(formVersionId);
        var review = await reviewRepository.FindLatestByOperationAndFormVersionAsync(
            AIGenerationOperations.FormWorksheet, formVersionId);
        review!.SetStatus(status);

        var service = CreateService(
            Substitute.For<IRepository<ApplicationFormVersion, Guid>>(),
            Substitute.For<IAIGenerationAppService>(),
            formVersionRepository,
            worksheetRepository,
            generationReviewRepository: reviewRepository);
        service.LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>();

        var result = await service.GetPendingAiWorksheetAsync(formVersionId);

        result.ShouldBeNull();
    }

    private static Worksheet BuildAiWorksheet(Guid formId, Guid formVersionId, bool published, int fieldCount = 1)
    {
        var worksheet = new Worksheet(
            Guid.NewGuid(),
            AiWorksheetSuggestionName.Build(formVersionId),
            "AI Worksheet");
        worksheet.SetPublished(published);

        var section = new WorksheetSection(Guid.NewGuid(), "Suggested Fields")
        {
            Worksheet = worksheet
        };
        worksheet.AddSection(section);

        for (var index = 0; index < fieldCount; index++)
        {
            var field = new CustomField(
                Guid.NewGuid(),
                $"Field{index}",
                worksheet.Name,
                index == 0 ? "Project Name" : $"Field {index}",
                CustomFieldType.Text,
                "{}");
            field.Section = section;
            section.Fields.Add(field);
        }

        return worksheet;
    }

    [Fact]
    public void MappingReadService_Should_Use_Canonical_CustomField_Name_For_Worksheet_Field_Name()
    {
        var worksheet = new Worksheet(Guid.NewGuid(), "customfields-v1", "Custom Fields");
        var section = new WorksheetSection(Guid.NewGuid(), "section");
        section.Worksheet = worksheet;
        section.Fields.Add(new CustomField(
            Guid.NewGuid(),
            "CustomField2",
            worksheet.Name,
            "Custom Field 2",
            CustomFieldType.Text,
            "{\"required\": false, \"maxLength\": 4294967295, \"minLength\": 0}"));
        worksheet.AddSection(section);

        var method = typeof(ApplicationFormVersionMappingReadService)
            .GetMethod("MapWorksheet", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (WorksheetMappingFieldsDto)method!.Invoke(null, [worksheet])!;

        var field = result.Fields.Single();
        field.Name.ShouldBe("custom_customfields-v1_customfield2.Text");
    }

    [Fact]
    public void MappingReadService_Should_Exclude_System_Fields_From_Chefs_Fields()
    {
        const string availableChefsFields = """
        {
          "ProjectName": { "type": "textfield", "label": "Project Name" },
          "SubmissionId": { "type": "textfield", "label": "Submission ID" },
          "SubmissionDate": { "type": "datetime", "label": "Submission Date" },
          "ConfirmationId": { "type": "textfield", "label": "Confirmation ID" }
        }
        """;

        var method = typeof(ApplicationFormVersionMappingReadService)
            .GetMethod("BuildChefsFields", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (List<MappingFieldDto>)method!.Invoke(null, [availableChefsFields])!;

        result.Select(field => field.Name).ShouldBe(["ProjectName"]);
    }

    [Fact]
    public void MappingReadService_Should_Exclude_System_Fields_From_Unity_Core_Fields()
    {
        var method = typeof(ApplicationFormVersionMappingReadService)
            .GetMethod("BuildUnityCoreFields", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (List<MappingFieldDto>)method!.Invoke(null, [])!;

        result.Select(field => field.Name).ShouldNotContain("ConfirmationId");
        result.Select(field => field.Name).ShouldNotContain("SubmissionDate");
        result.Select(field => field.Name).ShouldNotContain("SubmissionId");
        result.Select(field => field.Name).ShouldContain("ProjectName");
    }

    private static ApplicationFormVersionAppService CreateService(
        IRepository<ApplicationFormVersion, Guid> repository,
        IAIGenerationAppService aiGenerationAppService,
        IApplicationFormVersionRepository? formVersionRepository = null,
        IWorksheetRepository? worksheetRepository = null,
        IRepository<CustomField, Guid>? customFieldRepository = null,
        IGenerationReviewRepository? generationReviewRepository = null,
        IScoresheetRepository? scoresheetRepository = null,
        Unity.Flex.Domain.ScoresheetInstances.IScoresheetInstanceRepository? scoresheetInstanceRepository = null,
        Unity.Flex.Domain.WorksheetLinks.IWorksheetLinkRepository? worksheetLinkRepository = null,
        Unity.Flex.Domain.WorksheetInstances.IWorksheetInstanceRepository? worksheetInstanceRepository = null)
    {
        var featureChecker = Substitute.For<IFeatureChecker>();
        featureChecker.IsEnabledAsync(Arg.Any<string>()).Returns(true);
        var localizer = Substitute.For<IStringLocalizer<AIResource>>();
        var service = new ApplicationFormVersionAppService(
            repository,
            Substitute.For<IIntakeFormSubmissionMapper>(),
            Substitute.For<IUnitOfWorkManager>(),
            Substitute.For<IFormsApiService>(),
            formVersionRepository ?? Substitute.For<IApplicationFormVersionRepository>(),
            Substitute.For<IApplicationFormSubmissionRepository>(),
            new AIFeatureGuard(featureChecker),
            localizer,
            aiGenerationAppService,
            worksheetRepository ?? Substitute.For<IWorksheetRepository>(),
            customFieldRepository ?? Substitute.For<IRepository<CustomField, Guid>>(),
            generationReviewRepository ?? Substitute.For<IGenerationReviewRepository>(),
            worksheetLinkRepository ?? Substitute.For<Unity.Flex.Domain.WorksheetLinks.IWorksheetLinkRepository>(),
            scoresheetRepository ?? Substitute.For<IScoresheetRepository>(),
            worksheetInstanceRepository ?? Substitute.For<Unity.Flex.Domain.WorksheetInstances.IWorksheetInstanceRepository>(),
            scoresheetInstanceRepository ?? Substitute.For<Unity.Flex.Domain.ScoresheetInstances.IScoresheetInstanceRepository>());
        return service;
    }

    private static IGenerationReviewRepository CreateActiveWorksheetReviewRepository(Guid formVersionId)
    {
        var repository = Substitute.For<IGenerationReviewRepository>();
        var review = new GenerationReview(
            Guid.NewGuid(),
            AIGenerationOperations.FormWorksheet,
            formVersionId);
        repository.FindLatestByOperationAndFormVersionAsync(
                AIGenerationOperations.FormWorksheet,
                formVersionId)
            .Returns(review);
        return repository;
    }
}
