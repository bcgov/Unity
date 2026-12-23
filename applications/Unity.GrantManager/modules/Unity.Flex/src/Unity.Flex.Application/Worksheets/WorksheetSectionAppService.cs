using Microsoft.AspNetCore.Authorization;
using Unity.Flex.Permissions;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Flex.Domain.Worksheets;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Unity.Flex.Worksheets
{
    [Authorize]
    public class WorksheetSectionAppService(IWorksheetSectionRepository worksheetSectionRepository, IWorksheetRepository worksheetRepository) : FlexAppService, IWorksheetSectionAppService
    {
        public virtual async Task<WorksheetSectionDto> GetAsync(Guid id)
        {
            return ObjectMapper.Map<WorksheetSection, WorksheetSectionDto>(await worksheetSectionRepository.GetAsync(id, true));
        }

        [Authorize(FlexPermissions.Worksheets.Default)]
        public virtual async Task<WorksheetSectionDto> EditAsync(Guid id, EditSectionDto dto)
        {
            (Worksheet worksheet, WorksheetSection section) = await GetWorksheetAndSectionAsync(id);
            worksheet.EnsureEditable();

            string? definition = dto.FieldWidth is > 0
                ? JsonSerializer.Serialize(new { fieldWidth = dto.FieldWidth })
                : null;

            _ = worksheet.UpdateSection(section, dto.Name.Trim(), definition);
            return ObjectMapper.Map<WorksheetSection, WorksheetSectionDto>(section);
        }

        [Authorize(FlexPermissions.Worksheets.Default)]
        public virtual async Task<CustomFieldDto> CreateCustomFieldAsync(Guid id, CreateCustomFieldDto dto)
        {
            (Worksheet worksheet, WorksheetSection section) = await GetWorksheetAndSectionAsync(id);
            if (worksheet.Published) { throw new UserFriendlyException("Cannot add fields to a published worksheet"); }

            var customField = (new CustomField(Guid.NewGuid(),
                dto.Key,
                worksheet.Name,
                dto.Label,
                dto.Type,
                dto.Definition));

            section.AddField(customField);

            return ObjectMapper.Map<CustomField, CustomFieldDto>(customField);
        }

        [Authorize(FlexPermissions.Worksheets.Default)]
        public virtual async Task DeleteAsync(Guid id)
        {
            (Worksheet worksheet, WorksheetSection section) = await GetWorksheetAndSectionAsync(id);
            worksheet.EnsureEditable();
            worksheet.RemoveSection(section);
        }

        [Authorize(FlexPermissions.Worksheets.Default)]
        public virtual async Task ResequenceCustomFieldsAsync(Guid id, uint oldIndex, uint newIndex)
        {
            if (oldIndex == newIndex) return;
            (Worksheet worksheet, WorksheetSection section) = await GetWorksheetAndSectionAsync(id);
            worksheet.EnsureEditable();
            section.ResequenceField((int)oldIndex, (int)newIndex);
        }

        private async Task<(Worksheet worksheet, WorksheetSection section)> GetWorksheetAndSectionAsync(Guid sectionId)
        {
            var worksheet = await worksheetRepository.GetBySectionAsync(sectionId, true) ?? throw new EntityNotFoundException();
            var section = worksheet.Sections.FirstOrDefault(s => s.Id == sectionId) ?? throw new EntityNotFoundException();

            return (worksheet, section);
        }
    }
}
