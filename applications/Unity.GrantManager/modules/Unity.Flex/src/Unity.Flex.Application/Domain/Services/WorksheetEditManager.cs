using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Flex.Domain.Worksheets;
using Unity.Flex.Worksheets;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace Unity.Flex.Domain.Services
{
    /// <summary>
    /// Cut, copy, paste and undo/redo for the worksheet builder.
    /// </summary>
    public class WorksheetEditManager(IWorksheetRepository worksheetRepository,
        IUnitOfWorkManager unitOfWorkManager) : DomainService
    {
        // The limits of the name inputs in the builder modals. A longer name could not be saved again from there.
        private const int MaxFieldKeyLength = 25;
        private const int MaxSectionNameLength = 25;

        public virtual async Task<PasteWorksheetItemResultDto> PasteAsync(Guid worksheetId, PasteWorksheetItemDto input)
        {
            var target = await worksheetRepository.GetAsync(worksheetId, true);
            target.EnsureEditable();

            var source = (input.ItemType == WorksheetItemType.Section
                ? await worksheetRepository.GetBySectionAsync(input.SourceId, true)
                : await worksheetRepository.GetByFieldAsync(input.SourceId, true))
                ?? throw new BusinessException(FlexErrorCodes.WorksheetPasteSourceMissing);

            if (input.IsCut)
            {
                source.EnsureEditable();
            }

            var itemId = input.ItemType == WorksheetItemType.Section
                ? PasteSection(source, target, input)
                : PasteField(source, target, input);

            return new PasteWorksheetItemResultDto { ItemId = itemId, SourceWorksheetId = source.Id };
        }

        private Guid PasteSection(Worksheet source, Worksheet target, PasteWorksheetItemDto input)
        {
            var section = source.Sections.First(s => s.Id == input.SourceId);
            var isMoveWithinWorksheet = input.IsCut && source.Id == target.Id;

            if (isMoveWithinWorksheet && input.AfterItemId == section.Id)
            {
                return section.Id;
            }

            var siblingIds = target.GetOrderedSections().Select(s => s.Id);

            if (isMoveWithinWorksheet)
            {
                target.PlaceSection(section, GetIndexAfter(siblingIds.Where(id => id != section.Id), input.AfterItemId));
                return section.Id;
            }

            var copy = new WorksheetSection(GuidGenerator.Create(), GetUniqueSectionName(target, section.Name))
                .SetDefinition(section.Definition);
            var usedNames = GetFieldNames(target);

            foreach (var field in section.GetOrderedFields())
            {
                copy.CloneField(CopyField(field, target, usedNames));
            }

            target.PlaceSection(copy, GetIndexAfter(siblingIds, input.AfterItemId));

            if (input.IsCut)
            {
                source.RemoveSection(section);
            }

            return copy.Id;
        }

        private Guid PasteField(Worksheet source, Worksheet target, PasteWorksheetItemDto input)
        {
            var targetSection = target.Sections.FirstOrDefault(s => s.Id == input.TargetSectionId)
                ?? throw new BusinessException(FlexErrorCodes.WorksheetPasteTargetMissing);
            var sourceSection = source.Sections.First(s => s.Fields.Any(f => f.Id == input.SourceId));
            var field = sourceSection.Fields.First(f => f.Id == input.SourceId);
            var isMoveWithinWorksheet = input.IsCut && source.Id == target.Id;

            if (isMoveWithinWorksheet && input.AfterItemId == field.Id)
            {
                return field.Id;
            }

            var siblingIds = targetSection.GetOrderedFields().Select(f => f.Id);

            if (isMoveWithinWorksheet)
            {
                targetSection.MoveFieldHere(field, GetIndexAfter(siblingIds.Where(id => id != field.Id), input.AfterItemId));
                return field.Id;
            }

            var copy = CopyField(field, target, GetFieldNames(target));
            targetSection.InsertField(copy, GetIndexAfter(siblingIds, input.AfterItemId));

            if (input.IsCut)
            {
                sourceSection.RemoveField(field);
            }

            return copy.Id;
        }

        private CustomField CopyField(CustomField field, Worksheet target, HashSet<string> usedNames)
        {
            var key = GetUniqueFieldKey(field.Key, target.Name, usedNames);

            return new CustomField(GuidGenerator.Create(), key, target.Name, field.Label, field.Type, field.Definition)
                .SetEnabled(field.Enabled);
        }

        private static HashSet<string> GetFieldNames(Worksheet worksheet)
        {
            return [.. worksheet.Sections.SelectMany(s => s.Fields).Select(f => f.Name)];
        }

        private static string GetUniqueFieldKey(string key, string worksheetName, HashSet<string> usedNames)
        {
            var candidate = key;

            for (var number = 2; !usedNames.Add(CustomField.ConfigureName(candidate, worksheetName)); number++)
            {
                candidate = AppendSuffix(key, number.ToString(), MaxFieldKeyLength);
            }

            return candidate;
        }

        private static string GetUniqueSectionName(Worksheet worksheet, string name)
        {
            var candidate = name;

            for (var number = 2; worksheet.Sections.Any(s => s.Name == candidate); number++)
            {
                candidate = AppendSuffix(name, $" {number}", MaxSectionNameLength);
            }

            return candidate;
        }

        private static string AppendSuffix(string text, string suffix, int maxLength)
        {
            return text[..Math.Min(text.Length, maxLength - suffix.Length)] + suffix;
        }

        private static int GetIndexAfter(IEnumerable<Guid> orderedIds, Guid? afterId)
        {
            var ids = orderedIds.ToList();
            var index = afterId.HasValue ? ids.IndexOf(afterId.Value) : -1;
            return index < 0 ? ids.Count : index + 1;
        }

        public virtual async Task<WorksheetSnapshotDto> GetSnapshotAsync(Guid worksheetId)
        {
            return CreateSnapshot(await worksheetRepository.GetAsync(worksheetId, true));
        }

        private static WorksheetSnapshotDto CreateSnapshot(Worksheet worksheet)
        {
            var snapshot = new WorksheetSnapshotDto
            {
                Title = worksheet.Title,
                Sections = [.. worksheet.GetOrderedSections().Select(section => new WorksheetSectionSnapshotDto
                {
                    Id = section.Id,
                    Name = section.Name,
                    Definition = section.Definition,
                    Fields = [.. section.GetOrderedFields().Select(field => new CustomFieldSnapshotDto
                    {
                        Id = field.Id,
                        Key = field.Key,
                        Label = field.Label,
                        Type = field.Type,
                        Enabled = field.Enabled,
                        Definition = field.Definition
                    })]
                })]
            };

            // Hash is still empty here, so it does not feed into itself.
            snapshot.Hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));
            return snapshot;
        }

        /// <summary>
        /// Makes the worksheet match the snapshot. Items keep their ids, so sections and fields that were
        /// deleted since the snapshot come back as the same rows.
        /// </summary>
        public virtual async Task RestoreAsync(Guid worksheetId, WorksheetSnapshotDto snapshot, string expectedHash)
        {
            var worksheet = await worksheetRepository.GetAsync(worksheetId, true);
            worksheet.EnsureEditable();

            if (CreateSnapshot(worksheet).Hash != expectedHash)
            {
                throw new BusinessException(FlexErrorCodes.WorksheetSnapshotConflict);
            }

            ValidateSnapshot(snapshot, worksheet.Name);

            var sections = worksheet.Sections.ToDictionary(s => s.Id);
            var fields = worksheet.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Id);
            await ReviveRemovedItemsAsync(worksheetId, snapshot, sections, fields);

            worksheet.SetTitle(snapshot.Title);

            var keptIds = new HashSet<Guid>();
            uint sectionOrder = 0;

            foreach (var sectionSnapshot in snapshot.Sections)
            {
                sections[sectionSnapshot.Id].RestoreState(sectionSnapshot.Name, sectionSnapshot.Definition, ++sectionOrder);
                keptIds.Add(sectionSnapshot.Id);
                uint fieldOrder = 0;

                foreach (var field in sectionSnapshot.Fields)
                {
                    fields[field.Id].RestoreState(field.Key,
                        worksheet.Name,
                        field.Label,
                        field.Type,
                        field.Enabled,
                        field.Definition,
                        sectionSnapshot.Id,
                        ++fieldOrder);
                    keptIds.Add(field.Id);
                }
            }

            // Save the moves first. Otherwise removing a section would also delete the fields that just left it.
            await unitOfWorkManager.Current!.SaveChangesAsync();

            foreach (var section in worksheet.Sections.ToList())
            {
                foreach (var field in section.Fields.Where(f => !keptIds.Contains(f.Id)).ToList())
                {
                    section.RemoveField(field);
                }

                if (!keptIds.Contains(section.Id))
                {
                    worksheet.RemoveSection(section);
                }
            }
        }

        private async Task ReviveRemovedItemsAsync(Guid worksheetId,
            WorksheetSnapshotDto snapshot,
            Dictionary<Guid, WorksheetSection> sections,
            Dictionary<Guid, CustomField> fields)
        {
            var missingSectionIds = snapshot.Sections.Select(s => s.Id).Where(id => !sections.ContainsKey(id)).ToList();
            var missingFieldIds = snapshot.Sections.SelectMany(s => s.Fields).Select(f => f.Id).Where(id => !fields.ContainsKey(id)).ToList();

            if (missingSectionIds.Count > 0)
            {
                foreach (var section in await worksheetRepository.GetRemovedSectionsAsync(worksheetId, missingSectionIds))
                {
                    section.IsDeleted = false;
                    section.DeletionTime = null;
                    section.DeleterId = null;
                    sections.Add(section.Id, section);
                }
            }

            if (missingFieldIds.Count > 0)
            {
                foreach (var field in await worksheetRepository.GetRemovedFieldsAsync(worksheetId, missingFieldIds))
                {
                    field.IsDeleted = false;
                    field.DeletionTime = null;
                    field.DeleterId = null;
                    fields.Add(field.Id, field);
                }
            }

            // Ids that never belonged to this worksheet are not found, so a snapshot cannot take over other rows.
            if (!missingSectionIds.TrueForAll(sections.ContainsKey) || !missingFieldIds.TrueForAll(fields.ContainsKey))
            {
                throw new BusinessException(FlexErrorCodes.WorksheetSnapshotInvalid);
            }
        }

        // The snapshot comes from the browser, so it gets the same checks as any other edit.
        private static void ValidateSnapshot(WorksheetSnapshotDto snapshot, string worksheetName)
        {
            var fields = snapshot.Sections.SelectMany(s => s.Fields).ToList();

            var isValid = !string.IsNullOrWhiteSpace(snapshot.Title)
                && snapshot.Sections.TrueForAll(s => !string.IsNullOrWhiteSpace(s.Name) && (s.Definition == null || IsJson(s.Definition)))
                && fields.TrueForAll(f => !string.IsNullOrWhiteSpace(f.Key) && Enum.IsDefined(f.Type) && IsJson(f.Definition))
                && AllDistinct(snapshot.Sections.Select(s => s.Id))
                && AllDistinct(snapshot.Sections.Select(s => s.Name))
                && AllDistinct(fields.Select(f => f.Id))
                && AllDistinct(fields.Select(f => CustomField.ConfigureName(f.Key, worksheetName)));

            if (!isValid)
            {
                throw new BusinessException(FlexErrorCodes.WorksheetSnapshotInvalid);
            }
        }

        private static bool AllDistinct<T>(IEnumerable<T> values)
        {
            var seen = new HashSet<T>();
            return values.All(seen.Add);
        }

        private static bool IsJson(string value)
        {
            try
            {
                using var document = JsonDocument.Parse(value);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
