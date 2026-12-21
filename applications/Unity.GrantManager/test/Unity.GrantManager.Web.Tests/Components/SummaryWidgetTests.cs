using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using System;
using System.Threading.Tasks;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Web.Views.Shared.Components.Summary;
using Unity.GrantManager.Web.Views.Shared.Components.SummaryWidget;
using Volo.Abp.DependencyInjection;
using Xunit;

namespace Unity.GrantManager.Components
{
    [Collection(WebTestCollection.Name)]
    public class SummaryWidgetTests
    {
        private readonly IAbpLazyServiceProvider lazyServiceProvider;

        public SummaryWidgetTests(WebTestFixture fixture)
        {            
            lazyServiceProvider = fixture.Services.GetRequiredService<IAbpLazyServiceProvider>();            
        }

        [Fact]
        public async Task SummaryWidgetReturnsStatus()
        {
            var summaryDto = new GetSummaryDto()
            {
                ApprovedAmount = 1000,
                AssessmentResult = "FAIL",
                AssessmentStartDate = DateTime.UtcNow.ToString(),
                Batch = string.Empty,
                Category = "Banking",
                City = "Victoria",
                Community = string.Empty,
                EconomicRegion = "Canada",
                FinalDecisionDate = DateTime.UtcNow.ToString(),
                LikelihoodOfFunding = "LOW",
                OrganizationName = string.Empty,
                OrganizationNumber = string.Empty,
                ProjectBudget = 1000,
                RecommendedAmount = 10000,
                RequestedAmount = 1000,
                Sector = "Information Technology",
                Status = "Approved",
                SubmissionDate = new DateTime(2026, 1, 15, 20, 30, 0, DateTimeKind.Utc),
                TotalScore = "100"
            };

            // Arrange
            var appService = Substitute.For<IGrantApplicationsSummaryAppService>();
            appService.GetSummaryAsync(Arg.Any<Guid>()).Returns(summaryDto);

            var viewContext = new ViewContext
            {
                HttpContext = new DefaultHttpContext()
            };
            var viewComponentContext = new ViewComponentContext
            {
                ViewContext = viewContext
            };

            var viewComponent = new SummaryWidgetViewComponent(appService)
            {
                ViewComponentContext = viewComponentContext,
                LazyServiceProvider = lazyServiceProvider
            };

            //Act
            var result = await viewComponent.InvokeAsync(Guid.NewGuid(), true) as ViewViewComponentResult;
            SummaryWidgetViewModel? resultModel;

            resultModel = result!.ViewData!.Model! as SummaryWidgetViewModel;

            //Assert

            var expectedSector = "Information Technology";
            var expectedStatus = "Approved";
            var expectedLikelihoodOfFunding = "LOW";
            var expectedTotalScore = 100;
            var expectedAssessmentResult = "FAIL";
            var expectedSubmissionDate = "2026-01-15 12:30 PM (PCT)";
            
            resultModel!.Sector.ShouldBe(expectedSector);
            resultModel!.Status.ShouldBe(expectedStatus);
            resultModel!.LikelihoodOfFunding.ShouldBe(expectedLikelihoodOfFunding);
            resultModel.TotalScore.ShouldBe(expectedTotalScore);
            resultModel!.AssessmentResult.ShouldBe(expectedAssessmentResult);
            resultModel!.SubmissionDate.ShouldBe(expectedSubmissionDate);
        }
    }
}
