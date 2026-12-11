using Shouldly;
using Microsoft.Extensions.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Comments;
using Unity.GrantManager.Localization;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.GrantManager.Assessments
{
    public class AssessmentAppServiceTests : GrantManagerApplicationTestBase
    {
        private readonly IAssessmentAppService _assessmentAppService;
        private readonly IRepository<Application, Guid> _applicationsRepository;
        private readonly IRepository<Assessment, Guid> _assessmentRepository;
        private readonly IUnitOfWorkManager _unitOfWorkManager;

        public AssessmentAppServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
        {
            _assessmentAppService = GetRequiredService<IAssessmentAppService>();
            _applicationsRepository = GetRequiredService<IRepository<Application, Guid>>();
            _assessmentRepository = GetRequiredService<IRepository<Assessment, Guid>>();
            _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
        }

        [Fact]
        public void StartAssessmentPermissionError_Should_Have_A_User_Friendly_Message()
        {
            var localizer = GetRequiredService<IStringLocalizer<GrantManagerResource>>();

            var message = localizer[GrantManagerDomainErrorCodes.StartAssessmentPermissionRequired];

            message.ResourceNotFound.ShouldBeFalse();
            message.Value.ShouldBe("You need the \"Start Assessment\" permission to create an assessment and move this application to Under Assessment.");
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateAsync_Should_Create_Assessment()
        {
            // Arrange
            Login(GrantManagerTestData.User2_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var application = (await _applicationsRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken))[0];
            var assessments = (await _assessmentRepository.GetQueryableAsync()).Where(s => s.ApplicationId == application.Id).ToList();
            var count = assessments.Count;

            // Act
            _ = await _assessmentAppService.CreateAsync(new CreateAssessmentDto()
            {
                ApplicationId = application.Id
            });

            // Assert            
            var afterAssessments = (await _assessmentRepository.GetQueryableAsync()).Where(s => s.ApplicationId == application.Id).ToList();
            afterAssessments.Count.ShouldBe(count + 1);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateAsync_Should_Throw_On_Duplicate_Assessment()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var application = (await _applicationsRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken))[0];

            // Act

            // Assert            
            await Assert.ThrowsAsync<BusinessException>(async () =>
            await _assessmentAppService.CreateAsync(new CreateAssessmentDto()
            {
                ApplicationId = application.Id
            }));
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetCurrentUserAssessmentId_Should_Return_Guid_On_Existing_User_Assessment()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var application = (await _applicationsRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken))[0];
            var assessment = (await _assessmentRepository.GetQueryableAsync())
                .First(s => s.ApplicationId == application.Id && s.AssessorId == GrantManagerTestData.User1_UserId);

            // Act
            var assessmentId = await _assessmentAppService.GetCurrentUserAssessmentId(application.Id);

            // Assert            
            Assert.Equal(assessment.Id, assessmentId);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetCurrentUserAssessmentId_Should_Return_Null_On_Nonexisting_User_Assessment()
        {
            // Arrange
            Login(GrantManagerTestData.User2_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var application = (await _applicationsRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken))[0];

            // Act
            var assessmentId = await _assessmentAppService.GetCurrentUserAssessmentId(application.Id);

            // Assert
            Assert.Null(assessmentId);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public void GetAllActions_Returns_Assessment_Workflow_Actions_List()
        {
            var result = _assessmentAppService.GetAllActions();
            Assert.IsType<List<AssessmentAction>>(result);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetAllPermittedActions_Returns_Assessment_Workflow_Actions_List()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var assessment = (await _assessmentRepository.GetQueryableAsync())
                .First(s => s.AssessorId == GrantManagerTestData.User1_UserId);

            // Act
            var assessmentActions = await _assessmentAppService.GetPermittedActions(assessment.Id);

            // Assert            
            Assert.IsType<List<AssessmentAction>>(assessmentActions);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task ExecuteAssessmentActions_Should_Execute_Valid_State_Transition()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var assessment = (await _assessmentRepository.GetQueryableAsync())
                .First(s => s.AssessorId == GrantManagerTestData.User1_UserId);
            assessment.ApprovalRecommended = true;

            // Act
            var transitionedAssessment =
                await _assessmentAppService.ExecuteAssessmentAction(assessment.Id, AssessmentAction.Complete);

            // Assert            
            Assert.Equal(AssessmentState.COMPLETED, transitionedAssessment.Status);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task ExecuteAssessmentActions_Should_Fail_On_Invalid_State_Transition()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);

            using var uow = _unitOfWorkManager.Begin();
            var assessment = (await _assessmentRepository.GetQueryableAsync())
                .First(s => s.AssessorId == GrantManagerTestData.User1_UserId);

            // Assert
            await Assert.ThrowsAsync<BusinessException>(async () =>
                await _assessmentAppService.ExecuteAssessmentAction(assessment.Id, AssessmentAction.SendBack)
            );
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CloneFromAiAsync_Should_Throw_On_Non_AI_Assessment()
        {
            // Arrange
            Login(GrantManagerTestData.User1_UserId);
            SetFeatureEnabled("Unity.AI.Scoring", true);

            using var uow = _unitOfWorkManager.Begin();

            // Act & Assert — Assessment1_Id is a human assessment, not AI
            await Assert.ThrowsAsync<BusinessException>(async () =>
                await _assessmentAppService.CloneFromAiAsync(GrantManagerTestData.Assessment1_Id));
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CloneFromAiAsync_Should_Create_Human_Assessment_From_AI_Assessment()
        {
            // Arrange — User2 has no existing human assessment on Application1
            Login(GrantManagerTestData.User2_UserId);
            SetFeatureEnabled("Unity.AI.Scoring", true);

            using var uow = _unitOfWorkManager.Begin();
            var beforeCount = (await _assessmentRepository.GetQueryableAsync())
                .Count(s => s.ApplicationId == GrantManagerTestData.Application1_Id && !s.IsAiAssessment);

            // Act
            var result = await _assessmentAppService.CloneFromAiAsync(GrantManagerTestData.AiAssessment1_Id);

            // Assert
            result.ShouldNotBeNull();
            result.IsAiAssessment.ShouldBe(false);
            var afterCount = (await _assessmentRepository.GetQueryableAsync())
                .Count(s => s.ApplicationId == GrantManagerTestData.Application1_Id && !s.IsAiAssessment);
            afterCount.ShouldBe(beforeCount + 1);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetDisplayList_Should_Exclude_AI_Assessment_When_Feature_Disabled()
        {
            // Arrange — Unity.AI.Scoring feature is disabled by default in test environment
            Login(GrantManagerTestData.User1_UserId);
            SetFeatureEnabled("Unity.AI.Scoring", false);

            using var uow = _unitOfWorkManager.Begin();

            // Act
            var result = await _assessmentAppService.GetDisplayList(GrantManagerTestData.Application1_Id);

            // Assert — AI assessment is seeded but should be filtered out
            result.ShouldNotBeNull();
            result.Data.ShouldNotContain(a => a.IsAiAssessment);
        }
    }
}
