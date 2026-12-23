using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Unity.Flex.Domain.Worksheets;
using Volo.Abp;
using Xunit;

namespace Unity.Flex.Worksheets
{
    /// <summary>
    /// Cut, copy, paste, undo and redo in the worksheet builder.
    /// </summary>
    public class WorksheetEditingTests : FlexApplicationTestBase
    {
        private readonly IWorksheetAppService _worksheetAppService;
        private readonly IWorksheetSectionAppService _sectionAppService;
        private readonly ICustomFieldAppService _fieldAppService;
        private readonly IWorksheetRepository _worksheetRepository;

        public WorksheetEditingTests(ITestOutputHelper outputHelper) : base(outputHelper)
        {
            _worksheetAppService = GetRequiredService<IWorksheetAppService>();
            _sectionAppService = GetRequiredService<IWorksheetSectionAppService>();
            _fieldAppService = GetRequiredService<ICustomFieldAppService>();
            _worksheetRepository = GetRequiredService<IWorksheetRepository>();
        }

        [Fact]
        public async Task Should_Paste_Copied_Field_Below_Target_With_Unique_Key()
        {
            var id = await CreateWorksheetAsync("copyfield-v1", ("One", ["a", "b"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);

            await PasteFieldAsync(id, before.Sections[0].Fields[0].Id, before.Sections[0].Id, before.Sections[0].Fields[0].Id);
            await PasteFieldAsync(id, before.Sections[0].Fields[0].Id, before.Sections[0].Id, null);

            (await DescribeAsync(id)).ShouldBe("One:a,a2,b,a3");
        }

        [Fact]
        public async Task Should_Keep_Generated_Key_Within_The_Length_The_Builder_Accepts()
        {
            var key = new string('k', 25);
            var id = await CreateWorksheetAsync("longkey-v1", ("One", [key]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);

            await PasteFieldAsync(id, before.Sections[0].Fields[0].Id, before.Sections[0].Id, null);

            (await DescribeAsync(id)).ShouldBe($"One:{key},{new string('k', 24)}2");
        }

        [Fact]
        public async Task Should_Move_Cut_Field_And_Keep_Its_Id()
        {
            var id = await CreateWorksheetAsync("cutfield-v1", ("One", ["a", "b"]), ("Two", ["c", "d"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            var field = before.Sections[0].Fields[0];

            await PasteFieldAsync(id, field.Id, before.Sections[1].Id, before.Sections[1].Fields[0].Id, isCut: true);

            (await DescribeAsync(id)).ShouldBe("One:b|Two:c,a,d");
            (await _worksheetAppService.GetSnapshotAsync(id)).Sections[1].Fields[1].Id.ShouldBe(field.Id);
        }

        [Fact]
        public async Task Should_Move_Cut_Field_Within_Its_Section()
        {
            var id = await CreateWorksheetAsync("cutsame-v1", ("One", ["a", "b", "c"]));
            var section = (await _worksheetAppService.GetSnapshotAsync(id)).Sections[0];

            await PasteFieldAsync(id, section.Fields[0].Id, section.Id, section.Fields[1].Id, isCut: true);
            (await DescribeAsync(id)).ShouldBe("One:b,a,c");

            await PasteFieldAsync(id, section.Fields[0].Id, section.Id, section.Fields[0].Id, isCut: true);
            (await DescribeAsync(id)).ShouldBe("One:b,a,c");
        }

        [Fact]
        public async Task Should_Paste_Section_From_Published_Worksheet_But_Not_Cut_It()
        {
            var sourceId = await CreateWorksheetAsync("published-v1", ("One", ["a", "b"]));
            var targetId = await CreateWorksheetAsync("target-v1", ("One", ["a"]), ("Two", ["z"]));
            await _worksheetAppService.PublishAsync(sourceId);
            var source = await _worksheetAppService.GetSnapshotAsync(sourceId);
            var target = await _worksheetAppService.GetSnapshotAsync(targetId);

            await PasteSectionAsync(targetId, source.Sections[0].Id, target.Sections[0].Id);
            (await DescribeAsync(targetId)).ShouldBe("One:a|One 2:a2,b|Two:z");

            var exception = await PasteSectionAsync(targetId, source.Sections[0].Id, null, isCut: true).ShouldThrowAsync<BusinessException>();
            exception.Code.ShouldBe(FlexErrorCodes.WorksheetPublished);
            (await DescribeAsync(sourceId)).ShouldBe("One:a,b");
        }

        [Fact]
        public async Task Should_Move_Cut_Section_To_Another_Worksheet_And_Undo_Both_Sides()
        {
            var sourceId = await CreateWorksheetAsync("cutfrom-v1", ("One", ["a", "b"]), ("Two", ["c"]));
            var targetId = await CreateWorksheetAsync("cutto-v1", ("Main", ["z"]));
            var source = await _worksheetAppService.GetSnapshotAsync(sourceId);
            var target = await _worksheetAppService.GetSnapshotAsync(targetId);

            await PasteSectionAsync(targetId, source.Sections[0].Id, null, isCut: true);
            (await DescribeAsync(sourceId)).ShouldBe("Two:c");
            (await DescribeAsync(targetId)).ShouldBe("Main:z|One:a,b");

            await RestoreAsync(sourceId, source);
            await RestoreAsync(targetId, target);
            (await DescribeAsync(sourceId)).ShouldBe("One:a,b|Two:c");
            (await DescribeAsync(targetId)).ShouldBe("Main:z");
        }

        [Fact]
        public async Task Should_Reorder_Cut_Section_Within_Its_Worksheet()
        {
            var id = await CreateWorksheetAsync("cutsection-v1", ("One", ["a"]), ("Two", ["b"]), ("Three", ["c"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);

            await PasteSectionAsync(id, before.Sections[0].Id, before.Sections[2].Id, isCut: true);

            (await DescribeAsync(id)).ShouldBe("Two:b|Three:c|One:a");
        }

        [Fact]
        public async Task Should_Reject_Paste_When_Source_Was_Deleted()
        {
            var id = await CreateWorksheetAsync("gone-v1", ("One", ["a"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            await _fieldAppService.DeleteAsync(before.Sections[0].Fields[0].Id);

            var exception = await PasteFieldAsync(id, before.Sections[0].Fields[0].Id, before.Sections[0].Id, null)
                .ShouldThrowAsync<BusinessException>();

            exception.Code.ShouldBe(FlexErrorCodes.WorksheetPasteSourceMissing);
        }

        [Fact]
        public async Task Should_Undo_And_Redo_Section_Delete()
        {
            var id = await CreateWorksheetAsync("deletesection-v1", ("One", ["a", "b"]), ("Two", ["c"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            await _sectionAppService.DeleteAsync(before.Sections[0].Id);
            var after = await _worksheetAppService.GetSnapshotAsync(id);

            await RestoreAsync(id, before);
            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(before.Hash);

            await RestoreAsync(id, after);
            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(after.Hash);

            await RestoreAsync(id, before);
            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(before.Hash);
        }

        [Fact]
        public async Task Should_Undo_Edits_Moves_And_Deletes_Together()
        {
            var id = await CreateWorksheetAsync("combined-v1", ("One", ["a", "b"]), ("Two", ["c"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            var (one, two) = (before.Sections[0], before.Sections[1]);

            await _fieldAppService.MoveToSectionAsync(one.Fields[0].Id, two.Id, 0);
            await _fieldAppService.EditAsync(one.Fields[1].Id, new EditCustomFieldDto { Key = "changed", Label = "Changed", Type = CustomFieldType.Numeric });
            await _worksheetAppService.EditAsync(id, new EditWorksheetDto { Title = "Changed" });
            await _sectionAppService.DeleteAsync(two.Id);
            var after = await _worksheetAppService.GetSnapshotAsync(id);

            await RestoreAsync(id, before);
            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(before.Hash);

            await RestoreAsync(id, after);
            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(after.Hash);
        }

        [Fact]
        public async Task Should_Keep_Field_When_Redo_Moves_It_Out_Of_A_Removed_Section()
        {
            var id = await CreateWorksheetAsync("moveout-v1", ("One", ["a"]), ("Two", ["b"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            await _fieldAppService.MoveToSectionAsync(before.Sections[0].Fields[0].Id, before.Sections[1].Id, 1);
            await _sectionAppService.DeleteAsync(before.Sections[0].Id);
            var after = await _worksheetAppService.GetSnapshotAsync(id);
            await RestoreAsync(id, before);

            await RestoreAsync(id, after);

            (await DescribeAsync(id)).ShouldBe("Two:b,a");
        }

        [Fact]
        public async Task Should_Reject_Restore_When_Worksheet_Changed_Since()
        {
            var id = await CreateWorksheetAsync("conflict-v1", ("One", ["a"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            await _worksheetAppService.CreateSectionAsync(id, new CreateSectionDto { Name = "Someone else" });

            var exception = await _worksheetAppService.RestoreAsync(id, new RestoreWorksheetDto { Snapshot = before, ExpectedHash = before.Hash })
                .ShouldThrowAsync<BusinessException>();

            exception.Code.ShouldBe(FlexErrorCodes.WorksheetSnapshotConflict);
            (await DescribeAsync(id)).ShouldBe("One:a|Someone else:");
        }

        [Fact]
        public async Task Should_Reject_Snapshot_That_Uses_Another_Worksheets_Items()
        {
            var otherId = await CreateWorksheetAsync("other-v1", ("Other", ["x"]));
            var id = await CreateWorksheetAsync("mine-v1", ("One", ["a"]));
            var hash = (await _worksheetAppService.GetSnapshotAsync(id)).Hash;
            var foreign = await _worksheetAppService.GetSnapshotAsync(otherId);

            var exception = await _worksheetAppService.RestoreAsync(id, new RestoreWorksheetDto { Snapshot = foreign, ExpectedHash = hash })
                .ShouldThrowAsync<BusinessException>();

            exception.Code.ShouldBe(FlexErrorCodes.WorksheetSnapshotInvalid);
            (await DescribeAsync(otherId)).ShouldBe("Other:x");
        }

        [Fact]
        public async Task Should_Reject_Changes_To_Published_Worksheet()
        {
            var id = await CreateWorksheetAsync("locked-v1", ("One", ["a", "b"]), ("Two", ["c"]));
            var before = await _worksheetAppService.GetSnapshotAsync(id);
            await _worksheetAppService.PublishAsync(id);
            var section = before.Sections[0];

            var changes = new List<Func<Task>>
            {
                () => _fieldAppService.DeleteAsync(section.Fields[0].Id),
                () => _sectionAppService.DeleteAsync(section.Id),
                () => _sectionAppService.EditAsync(section.Id, new EditSectionDto { Name = "Renamed" }),
                () => _sectionAppService.ResequenceCustomFieldsAsync(section.Id, 0, 1),
                () => _worksheetAppService.ResequenceSectionsAsync(id, 0, 1),
                () => PasteFieldAsync(id, section.Fields[0].Id, section.Id, null),
                () => RestoreAsync(id, before)
            };

            foreach (var change in changes)
            {
                (await change().ShouldThrowAsync<BusinessException>()).Code.ShouldBe(FlexErrorCodes.WorksheetPublished);
            }

            (await _worksheetAppService.GetSnapshotAsync(id)).Hash.ShouldBe(before.Hash);
        }

        [Fact]
        public async Task Should_Give_Every_Item_Its_Own_Order_After_Reorder_And_Add()
        {
            var id = await CreateWorksheetAsync("order-v1", ("One", ["a", "b", "c", "d"]), ("Two", []), ("Three", []));
            var section = (await _worksheetAppService.GetSnapshotAsync(id)).Sections[0];

            await _sectionAppService.ResequenceCustomFieldsAsync(section.Id, 0, 3);
            await _worksheetAppService.ResequenceSectionsAsync(id, 0, 2);
            await _fieldAppService.DeleteAsync(section.Fields[1].Id);
            await _sectionAppService.CreateCustomFieldAsync(section.Id, new CreateCustomFieldDto { Key = "e", Label = "e", Type = CustomFieldType.Text });

            var worksheet = await _worksheetRepository.GetAsync(id, true);
            worksheet.Sections.Select(s => s.Order).ShouldBeUnique();
            worksheet.Sections.SelectMany(s => s.Fields).Select(f => f.Order).ShouldBeUnique();
            (await DescribeAsync(id)).ShouldBe("Two:|Three:|One:c,d,a,e");
        }

        private async Task<Guid> CreateWorksheetAsync(string name, params (string Name, string[] Keys)[] sections)
        {
            var worksheet = new Worksheet(Guid.NewGuid(), name, name);

            foreach (var (sectionName, keys) in sections)
            {
                var section = new WorksheetSection(Guid.NewGuid(), sectionName) { Worksheet = worksheet };
                worksheet.AddSection(section);

                foreach (var key in keys)
                {
                    section.AddField(new CustomField(Guid.NewGuid(), key, worksheet.Name, key, CustomFieldType.Text, "{\"maxLength\": 10}"));
                }
            }

            await _worksheetRepository.InsertAsync(worksheet, true);
            return worksheet.Id;
        }

        private async Task RestoreAsync(Guid id, WorksheetSnapshotDto snapshot)
        {
            var current = await _worksheetAppService.GetSnapshotAsync(id);
            await _worksheetAppService.RestoreAsync(id, new RestoreWorksheetDto { Snapshot = snapshot, ExpectedHash = current.Hash });
        }

        private Task PasteFieldAsync(Guid worksheetId, Guid fieldId, Guid sectionId, Guid? afterId, bool isCut = false)
        {
            return _worksheetAppService.PasteAsync(worksheetId, new PasteWorksheetItemDto
            {
                ItemType = WorksheetItemType.Field,
                SourceId = fieldId,
                TargetSectionId = sectionId,
                AfterItemId = afterId,
                IsCut = isCut
            });
        }

        private Task PasteSectionAsync(Guid worksheetId, Guid sectionId, Guid? afterId, bool isCut = false)
        {
            return _worksheetAppService.PasteAsync(worksheetId, new PasteWorksheetItemDto
            {
                ItemType = WorksheetItemType.Section,
                SourceId = sectionId,
                AfterItemId = afterId,
                IsCut = isCut
            });
        }

        private async Task<string> DescribeAsync(Guid id)
        {
            var snapshot = await _worksheetAppService.GetSnapshotAsync(id);
            return string.Join('|', snapshot.Sections.Select(s => $"{s.Name}:{string.Join(',', s.Fields.Select(f => f.Key))}"));
        }
    }
}
