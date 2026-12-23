using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text.Json.Serialization;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Unity.Flex.Domain.Worksheets
{
    public class WorksheetSection : FullAuditedEntity<Guid>, IMultiTenant
    {
        // Navigation
        public virtual Guid WorksheetId { get; set; }

        [JsonIgnore]
        public virtual Worksheet Worksheet
        {
            set => _worksheet = value;
            get => _worksheet
                   ?? throw new InvalidOperationException("Uninitialized property: " + nameof(Worksheet));
        }
        private Worksheet? _worksheet;


        public virtual string Name { get; private set; } = string.Empty;
        public virtual uint Order { get; private set; }

        [Column(TypeName = "jsonb")]
        public virtual string? Definition { get; private set; }

        public virtual Collection<CustomField> Fields { get; private set; } = [];

        public Guid? TenantId { get; set; }

        protected WorksheetSection()
        {
            /* This constructor is for ORMs to be used while getting the entity from the database. */
        }

        public WorksheetSection(Guid id, string name)
        {
            Id = id;
            Name = name;
        }

        public WorksheetSection SetName(string name)
        {
            if (Worksheet.Sections.Any(s => s.Name == name && s.Id != Id))
                throw new UserFriendlyException("Cannot duplicate section names.");

            Name = name;
            return this;
        }

        // CreationTime and Id break ties between equal Order values; WorksheetQueryableExtensions sorts the same way.
        public List<CustomField> GetOrderedFields()
        {
            return [.. Fields.OrderBy(f => f.Order).ThenBy(f => f.CreationTime).ThenBy(f => f.Id)];
        }

        public WorksheetSection ResequenceField(int oldIndex, int newIndex)
        {
            ArrangeField(GetOrderedFields()[oldIndex], newIndex);
            return this;
        }

        /// <summary>
        /// Adds a new field at the given position and renumbers the section.
        /// </summary>
        internal WorksheetSection InsertField(CustomField field, int index)
        {
            ArrangeField(field, index);
            Fields.Add(field);
            return this;
        }

        /// <summary>
        /// Moves an existing field of the same worksheet to the given position in this section.
        /// Only the foreign key changes: taking the field out of its old collection would make EF Core delete it as an orphan.
        /// </summary>
        internal WorksheetSection MoveFieldHere(CustomField field, int index)
        {
            ArrangeField(field, index);
            field.SectionId = Id;
            return this;
        }

        internal WorksheetSection RestoreState(string name, string? definition, uint order)
        {
            Name = name;
            Definition = definition;
            Order = order;
            return this;
        }

        private void ArrangeField(CustomField field, int index)
        {
            var ordered = GetOrderedFields();
            ordered.Remove(field);
            ordered.Insert(Math.Clamp(index, 0, ordered.Count), field);

            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].SetOrder((uint)i + 1);
            }
        }

        private uint GetNextFieldOrder()
        {
            return Fields.Count == 0 ? 1 : Fields.Max(f => f.Order) + 1;
        }

        public WorksheetSection AddField(CustomField field)
        {
            if (Worksheet.Sections.SelectMany(s => s.Fields).Any(s => s.Name == field.Name && s.Id != field.Id))
                throw new UserFriendlyException("Cannot duplicate field names for a worksheet.");

            field = field.SetOrder(GetNextFieldOrder());

            Fields.Add(field);
            return this;
        }

        internal WorksheetSection CloneField(CustomField clonedField)
        {
            clonedField = clonedField.SetOrder(GetNextFieldOrder());

            Fields.Add(clonedField);
            return this;
        }

        public WorksheetSection SetOrder(uint order)
        {
            Order = order;
            return this;
        }

        public WorksheetSection SetDefinition(string? definition)
        {
            Definition = definition;
            return this;
        }

        public WorksheetSection RemoveField(CustomField field)
        {
            Fields.Remove(field);
            return this;
        }        
    }
}
