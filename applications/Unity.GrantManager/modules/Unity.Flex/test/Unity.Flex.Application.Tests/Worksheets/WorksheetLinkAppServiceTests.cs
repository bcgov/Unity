using System.Threading.Tasks;
using System;
using Unity.Flex.Domain.Worksheets;
using Xunit;

using Unity.Flex.WorksheetLinks;
using Shouldly;
using Unity.Flex.Domain.WorksheetLinks;

namespace Unity.Flex.Worksheets
{
    public class WorksheetLinkAppServiceTests : FlexApplicationTestBase
    {
        private readonly IWorksheetLinkAppService _worksheetLinkAppService;
        private readonly IWorksheetRepository _worksheetRepository;
        private readonly IWorksheetLinkRepository _worksheetLinkRepository;

        public WorksheetLinkAppServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
        {
            _worksheetRepository = GetRequiredService<IWorksheetRepository>();
            _worksheetLinkAppService = GetRequiredService<IWorksheetLinkAppService>();
            _worksheetLinkRepository = GetRequiredService<IWorksheetLinkRepository>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task UpdateWorksheetLinks()
        {
            // Arrange
            var correlationProviderForm = "Form Version";
            var correlationProviderWs = "Application";
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get", "Get Me"), true, TestContext.Current.CancellationToken);
            var worksheetDb2 = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get2", "Get Me 2"), true, TestContext.Current.CancellationToken);

            // Act
            _ = await _worksheetLinkAppService.UpdateWorksheetLinksAsync(new UpdateWorksheetLinksDto()
            {
                CorrelationId = Guid.NewGuid(),
                CorrelationProvider = correlationProviderForm,
                WorksheetAnchors = [
                    new ( worksheetDb.Id, correlationProviderWs, 1 ),
                    new ( worksheetDb2.Id, correlationProviderWs, 2 )
                ]
            });

            // Assert
            var worksheetLinks = await _worksheetLinkRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken);
            worksheetLinks.Count.ShouldBe(2);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task UpdateWorksheetLinks_WithDeletion()
        {
            // Arrange
            var correlationId = Guid.NewGuid();
            var correlationProviderForm = "Form Version";
            var correlationProviderWs = "Application";
            var anchor = "UiAnchor";
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get", "Get Me"), true, TestContext.Current.CancellationToken);
            var worksheetDb2 = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get2", "Get Me 2"), true, TestContext.Current.CancellationToken);
            await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheetDb.Id, correlationId, correlationProviderForm, anchor), true, TestContext.Current.CancellationToken);
            await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheetDb2.Id, correlationId, correlationProviderForm, anchor), true, TestContext.Current.CancellationToken);

            // Act

            _ = await _worksheetLinkAppService.UpdateWorksheetLinksAsync(new UpdateWorksheetLinksDto()
            {
                CorrelationId = correlationId,
                CorrelationProvider = correlationProviderForm,
                WorksheetAnchors = [
                    new ( worksheetDb.Id, correlationProviderWs, 1 )
                ]
            });

            // Assert
            var worksheetLinks = await _worksheetLinkRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken);
            worksheetLinks.Count.ShouldBe(1);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetListByCorrelation()
        {
            // Arrange
            var correlationId = Guid.NewGuid();
            var correlationProvider = "Unit Test";
            var anchor = "Anchor";

            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get", "Get Me"), true, TestContext.Current.CancellationToken);
            _ = await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheetDb.Id, correlationId, correlationProvider, anchor), true, TestContext.Current.CancellationToken);

            // Act
            var worksheets = await _worksheetLinkAppService.GetListByCorrelationAsync(correlationId, correlationProvider);

            // Assert
            worksheets.Count.ShouldBe(1);
            worksheets[0].Worksheet.Title = "Get Me";
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetListByWorksheet()
        {
            // Arrange
            var correlationId = Guid.NewGuid();
            var correlationProvider = "Unit Test";
            var anchor = "Anchor";

            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get", "Get Me"), true, TestContext.Current.CancellationToken);
            _ = await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheetDb.Id, correlationId, correlationProvider, anchor), true, TestContext.Current.CancellationToken);

            // Act
            var worksheets = await _worksheetLinkAppService.GetListByWorksheetAsync(worksheetDb.Id, correlationProvider);

            // Assert
            worksheets.Count.ShouldBe(1);
            worksheets[0].Worksheet.Title = "Get Me";
        }
    }
}

