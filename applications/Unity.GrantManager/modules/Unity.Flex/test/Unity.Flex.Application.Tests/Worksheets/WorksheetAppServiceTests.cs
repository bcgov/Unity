using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.Flex.Domain.WorksheetLinks;
using Unity.Flex.Domain.Worksheets;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.Flex.Worksheets
{
    public class WorksheetAppServiceTests : FlexApplicationTestBase
    {
        private readonly IWorksheetAppService _worksheetAppService;
        private readonly IWorksheetRepository _worksheetRepository;
        private readonly IWorksheetLinkRepository _worksheetLinkRepository;
        private readonly IUnitOfWorkManager _unitOfWorkManager;

        public WorksheetAppServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
        {
            _worksheetAppService = GetRequiredService<IWorksheetAppService>();
            _worksheetRepository = GetRequiredService<IWorksheetRepository>();
            _worksheetLinkRepository = GetRequiredService<IWorksheetLinkRepository>();
            _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheet()
        {
            // Arrange           
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Get", "Get Me"), true, TestContext.Current.CancellationToken);

            // Act
            var worksheet = await _worksheetAppService.GetAsync(worksheetDb.Id);

            // Assert
            worksheet.ShouldNotBeNull();
            worksheet.Title.ShouldBe("Get Me");
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task EditWorksheet()
        {
            // Arrange           
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Edit", "Edit Me"), true, TestContext.Current.CancellationToken);

            // Act
            var worksheet = await _worksheetAppService.EditAsync(worksheetDb.Id, new EditWorksheetDto() { Title = "Okay, sure" });

            // Assert
            var editedWorksheet = await _worksheetAppService.GetAsync(worksheet.Id);

            editedWorksheet.ShouldNotBeNull();
            editedWorksheet.Title.ShouldBe("Okay, sure");
        }


        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheetListByCorrelation_ShouldBeEmptyList()
        {
            // Arrange           
            var correlationId = Guid.NewGuid();
            var correlationProvider = "UnitTest";

            // Act
            var result = await _worksheetAppService.GetListByCorrelationAsync(correlationId, correlationProvider);

            // Assert
            result.Count.ShouldBe(0);
        }


        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheetListByCorrelation_ShouldHaveOne()
        {
            // Arrange           
            var correlationId = Guid.NewGuid();
            var correlationProvider = "UnitTest";
            var anchor = "UnitTest";

            var worksheet = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Ws", "Ws"), true, TestContext.Current.CancellationToken);
            _ = await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheet.Id, correlationId, correlationProvider, anchor), true, TestContext.Current.CancellationToken);

            // Act
            var result = await _worksheetAppService.GetListByCorrelationAsync(correlationId, correlationProvider);

            // Assert
            result.Count.ShouldBe(1);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheetListByCorrelationAnchor_ShouldBeEmpty()
        {
            // Arrange           
            var correlationId = Guid.NewGuid();
            var correlationProvider = "UnitTest";
            var anchor = "Unit Test";

            // Act
            var result = await _worksheetAppService.GetListByCorrelationAnchorAsync(correlationId, correlationProvider, anchor);

            // Assert
            result.Count.ShouldBe(0);
        }


        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheetListByCorrelationAnchor_ShouldHaveOne()
        {
            // Arrange           
            var correlationId = Guid.NewGuid();
            var correlationProvider = "UnitTest";
            var anchor = "UnitTest";

            var worksheet = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Ws", "Ws"), true, TestContext.Current.CancellationToken);
            _ = await _worksheetLinkRepository.InsertAsync(new WorksheetLink(Guid.NewGuid(), worksheet.Id, correlationId, correlationProvider, anchor), true, TestContext.Current.CancellationToken);

            // Act
            var result = await _worksheetAppService.GetListByCorrelationAnchorAsync(correlationId, correlationProvider, anchor);

            // Assert
            result.Count.ShouldBe(1);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task DeleteWorksheet()
        {
            // Arrange           
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Delete", "Delete Me"), true, TestContext.Current.CancellationToken);

            // Act
            var worksheet = await _worksheetAppService.GetAsync(worksheetDb.Id);
            await _worksheetAppService.DeleteAsync(worksheet.Id);

            // Assert
            _ = _worksheetAppService.GetAsync(worksheet.Id).ShouldThrowAsync<EntityNotFoundException>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task Exists_ShouldBeTrue()
        {
            // Arrange           
            var worksheetDb = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Exists", "I Exist"), true, TestContext.Current.CancellationToken);

            // Act
            var exists = await _worksheetAppService.ExistsAsync(worksheetDb.Id);

            // Assert
            exists.ShouldBeTrue();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task Exists_ShouldBeFalse()
        {
            // Arrange           
            _ = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Exists", "I Exist"), true, TestContext.Current.CancellationToken);

            // Act
            var exists = await _worksheetAppService.ExistsAsync(Guid.NewGuid());

            // Assert
            exists.ShouldBeFalse();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task PublishWorksheet()
        {
            // Arrange           
            var worksheet = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(), "Publish", "PublishMe"), true, TestContext.Current.CancellationToken);

            // Act
            _ = await _worksheetAppService.PublishAsync(worksheet.Id);

            // Assert
            var worksheetPublished = await _worksheetRepository.GetAsync(worksheet.Id);
            worksheetPublished.Published.ShouldBeTrue();
            worksheetPublished.ReportViewName.ShouldBeNullOrEmpty();
            worksheetPublished.ReportKeys.ShouldBeNullOrEmpty();
        }


        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateWorksheet()
        {
            // Arrange           
            var title = "New Worksheet";
            var name = "New Worksheet";
            var sanitizedName = "newworksheet";

            // Act
            var applicationDto = await _worksheetAppService.CreateAsync(new CreateWorksheetDto()
            {
                Name = name,
                Sections = [],
                Title = title
            });

            // Assert
            var worksheet = await _worksheetRepository.GetAsync(applicationDto.Id);
            worksheet.Title.ShouldBe(title);
            worksheet.Name.ShouldBe(sanitizedName);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateWorksheet_DuplicateName_ShouldFail()
        {
            // Arrange           
            var title = "Duplicate Name Test";
            var name = "Duplicate Name Test";
            _ = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(),
               name,
               title), true, TestContext.Current.CancellationToken);

            // Act & Assert
            await _worksheetAppService.CreateAsync(new CreateWorksheetDto()
            {
                Name = name,
                Sections = [],
                Title = title
            })
            .ShouldThrowAsync<UserFriendlyException>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateWorksheetSection()
        {
            // Arrange
            var sectionTest = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(),
                "Section Test",
                "Section Test"), true, TestContext.Current.CancellationToken);

            // Act
            _ = await _worksheetAppService.CreateSectionAsync(sectionTest.Id, new CreateSectionDto()
            {
                Name = "Section1"
            });

            // Assert
            var worksheet = await _worksheetRepository.GetAsync(sectionTest.Id, true);
            worksheet.Sections.Count.ShouldBe(1);
        }

        // Section: 1, 2, 3, 4, 5
        // 1, 2, 1, 4, 5
        // 3, 1, 2, 4, 5

        [Theory]
        [Trait("Category", "Integration")]
        [InlineData(2, 0, "Section 3", "Section 1", "Section 2", "Section 4", "Section 5")]
        [InlineData(3, 0, "Section 4", "Section 1", "Section 2", "Section 3", "Section 5")]
        [InlineData(1, 4, "Section 1", "Section 3", "Section 4", "Section 5", "Section 2")]
        [InlineData(1, 1, "Section 1", "Section 2", "Section 3", "Section 4", "Section 5")]
        [InlineData(2, 3, "Section 1", "Section 2", "Section 4", "Section 3", "Section 5")]
        [InlineData(3, 2, "Section 1", "Section 2", "Section 4", "Section 3", "Section 5")]
        [InlineData(4, 0, "Section 5", "Section 1", "Section 2", "Section 3", "Section 4")]
        [InlineData(0, 4, "Section 2", "Section 3", "Section 4", "Section 5", "Section 1")]
        public async Task ResequenceWorksheetSections(uint srcIndx, 
            uint targetIndx, 
            string newSequence1Name,
            string newSequence2Name,
            string newSequence3Name,
            string newSequence4Name,
            string newSequence5Name)
        {
            // Arrange
            var name = "resequenceme-v1";
            var title = "Resequence Me";
            var section1Name = "Section 1";
            var section2Name = "Section 2";
            var section3Name = "Section 3";
            var section4Name = "Section 4";
            var section5Name = "Section 5";

            // Setup worksheets to reqsequence (order 1, 2, 3, 4, 5 matching names)
            using var uow = _unitOfWorkManager.Begin();
            var newWorksheet = new Worksheet(Guid.NewGuid(), name, title);
            var section1 = new WorksheetSection(Guid.NewGuid(), section1Name).SetOrder(1);            
            var section2 = new WorksheetSection(Guid.NewGuid(), section2Name).SetOrder(2);            
            var section3 = new WorksheetSection(Guid.NewGuid(), section3Name).SetOrder(3);
            var section4 = new WorksheetSection(Guid.NewGuid(), section4Name).SetOrder(4);
            var section5 = new WorksheetSection(Guid.NewGuid(), section5Name).SetOrder(5);            
            newWorksheet.Sections.Add(section1);
            newWorksheet.Sections.Add(section2);
            newWorksheet.Sections.Add(section3);
            newWorksheet.Sections.Add(section4);
            newWorksheet.Sections.Add(section5);
            await _worksheetRepository.InsertAsync(newWorksheet, true, TestContext.Current.CancellationToken);
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            // section 1 = index 0
            // section 2 = index 1
            // section 3 = index 2
            // section 4 = index 3
            // section 5 = index 4

            // Act
            await _worksheetAppService.ResequenceSectionsAsync(newWorksheet.Id, srcIndx, targetIndx);

            // Assert            
            var resequencedWorksheet = await _worksheetRepository.GetAsync(newWorksheet.Id, true);
            var sections = resequencedWorksheet.Sections.OrderBy(s => s.Order).ToList();
            sections[0].Name.ShouldBe(newSequence1Name);
            sections[1].Name.ShouldBe(newSequence2Name);
            sections[2].Name.ShouldBe(newSequence3Name);
            sections[3].Name.ShouldBe(newSequence4Name);
            sections[4].Name.ShouldBe(newSequence5Name);
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateWorksheetSection_DuplicateName_ShouldFail()
        {
            // Arrange           
            var title = "Duplicate Section Test";
            var name = "Duplicate Section Test";
            var sectionName = "Duplicate";
            var newDupSection = new Worksheet(Guid.NewGuid(),
               name,
               title);

            newDupSection.Sections.Add(new WorksheetSection(Guid.NewGuid(), sectionName));
            await _worksheetRepository.InsertAsync(newDupSection, true, TestContext.Current.CancellationToken);

            // Act & Assert
            _ = await _worksheetAppService.CreateSectionAsync(newDupSection.Id, new CreateSectionDto()
            {
                Name = "Duplicate"
            })
            .ShouldThrowAsync<UserFriendlyException>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task CreateWorksheetSection_ExceptionForPublishedWorksheet()
        {
            // Arrange
            var worksheet = new Worksheet(Guid.NewGuid(),
                "Section Test",
                "Section Test");

            var sectionTest = await _worksheetRepository.InsertAsync(worksheet, true, TestContext.Current.CancellationToken);

            await _worksheetAppService.PublishAsync(sectionTest.Id);

            // Act and Assert
            _ = await _worksheetAppService.CreateSectionAsync(sectionTest.Id, new CreateSectionDto()
            {
                Name = "Section1"
            })
            .ShouldThrowAsync<UserFriendlyException>();

        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetWorksheetList()
        {
            // Arrange           
            var title1 = "Title 1";
            var name1 = "Name 1";
            var title2 = "Title 2";
            var name2 = "Name 2";
            var title3 = "Title 3";
            var name3 = "Name 3";
            _ = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(),
               name1,
               title1), true, TestContext.Current.CancellationToken);
            _ = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(),
               name2,
               title2), true, TestContext.Current.CancellationToken);
            _ = await _worksheetRepository.InsertAsync(new Worksheet(Guid.NewGuid(),
               name3,
               title3), true, TestContext.Current.CancellationToken);

            // Act
            var worksheets = _ = await _worksheetAppService.GetListAsync();

            // Assert
            worksheets.Count.ShouldBe(3);
        }

        [Theory]
        [InlineData(25)]
        [InlineData(17)]
        [InlineData(null)]
        [Trait("Category", "Integration")]
        public async Task CloneWorksheet(int? fieldWidth)
        {
            // Arrange           
            var name = "cloneme-v1";
            var title = "Clone Me";
            var sectionName = "Cloned Section";

            using var uow = _unitOfWorkManager.Begin();
            var wsToClone = new Worksheet(Guid.NewGuid(), name, title);
            var sectionToClone = new WorksheetSection(Guid.NewGuid(), "Original Section");
            wsToClone.Sections.Add(sectionToClone);
            await _worksheetRepository.InsertAsync(wsToClone, true, TestContext.Current.CancellationToken);
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            wsToClone.Sections[0].AddField(new CustomField(Guid.NewGuid(), "key", wsToClone.Name, "label", CustomFieldType.Text, null));
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            await GetRequiredService<IWorksheetSectionAppService>().EditAsync(sectionToClone.Id, new EditSectionDto
            {
                Name = sectionName,
                FieldWidth = fieldWidth
            });
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            wsToClone = await _worksheetRepository.GetAsync(wsToClone.Id);

            // Act
            var cloned = await _worksheetAppService.CloneAsync(wsToClone.Id);
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            var clonedDb = await _worksheetRepository.GetAsync(cloned.Id);
            clonedDb.ShouldNotBeNull();
            clonedDb.Sections.Count.ShouldBe(1);
            clonedDb.Sections[0].Name.ShouldBe(sectionName);
            clonedDb.Sections[0].Definition.ShouldBe(sectionToClone.Definition);
            cloned.Sections[0].FieldWidth.ShouldBe(fieldWidth);
            clonedDb.Sections[0].Fields.Count.ShouldBe(1);
            clonedDb.Sections[0].Fields[0].Label.ShouldBe("label");
        }

        [Theory]
        [InlineData(25)]
        [InlineData(17)]
        [InlineData(null)]
        [Trait("Category", "Integration")]
        public async Task ExportImportWorksheet_PreservesEditedSectionLayout(int? fieldWidth)
        {
            // Arrange
            using var uow = _unitOfWorkManager.Begin();
            var worksheet = new Worksheet(Guid.NewGuid(), "roundtrip-v1", "Round Trip");
            var section = new WorksheetSection(Guid.NewGuid(), "Original Section");
            worksheet.AddSection(section);
            await _worksheetRepository.InsertAsync(worksheet, true, TestContext.Current.CancellationToken);

            section.AddField(new CustomField(Guid.NewGuid(), "key", worksheet.Name, "label", CustomFieldType.Text, null));
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            var editedSection = await GetRequiredService<IWorksheetSectionAppService>().EditAsync(section.Id, new EditSectionDto
            {
                Name = "Edited Section",
                FieldWidth = fieldWidth
            });
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var exported = await _worksheetAppService.ExportWorksheet(worksheet.Id);
            await _worksheetAppService.ImportWorksheetAsync(new WorksheetImportDto
            {
                Name = exported.Name,
                Content = System.Text.Encoding.UTF8.GetString(exported.Content)
            });
            await uow.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            var imported = await _worksheetRepository.GetByNameAsync("roundtrip-v2", true);
            imported.ShouldNotBeNull();
            imported.Sections.Count.ShouldBe(1);
            imported.Sections[0].Name.ShouldBe(editedSection.Name);
            imported.Sections[0].Definition.ShouldBe(editedSection.Definition);
            imported.Sections[0].Fields.Count.ShouldBe(1);
            imported.Sections[0].Fields[0].Label.ShouldBe("label");

            var importedDto = await _worksheetAppService.GetAsync(imported.Id);
            importedDto.Sections[0].FieldWidth.ShouldBe(fieldWidth);
        }
    }
}
