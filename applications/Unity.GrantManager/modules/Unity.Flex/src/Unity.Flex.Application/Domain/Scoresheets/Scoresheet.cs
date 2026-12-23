using System;
using System.Collections.ObjectModel;
using System.Linq;
using Unity.Flex.Domain.ScoresheetInstances;
using Unity.Flex.Reporting;
using Unity.Flex.Scoresheets;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Unity.Flex.Domain.Scoresheets
{
    public class Scoresheet : FullAuditedAggregateRoot<Guid>, IMultiTenant, IReportableEntity<Scoresheet>
    {
        public virtual string Title { get; private set; } = string.Empty;
        public virtual string Name { get; private set; } = string.Empty;
        public virtual uint Version { get; set; } = 1;
        public virtual uint Order { get; set; } = 0;
        public virtual bool Published { get; set; } = false;
        public virtual bool IsArchived { get; private set; } = false;
        public Guid? TenantId { get; set; }

        // For reporting purposes
        public virtual string ReportColumns { get; set; } = string.Empty;
        public virtual string ReportKeys { get; set; } = string.Empty;
        public virtual string ReportViewName { get; set; } = string.Empty;

        public virtual Collection<ScoresheetSection> Sections { get; private set; } = [];
        public virtual Collection<ScoresheetInstance> Instances { get; private set; } = [];

        protected Scoresheet()
        {
            /* This constructor is for ORMs to be used while getting the entity from the database. */
        }

        public Scoresheet(Guid id,
        string title,
        string name)
        : base(id)
        {
            Id = id;
            SetTitle(title);
            SetName(name);
        }

        public Scoresheet SetTitle(string title)
        {
            title ??= string.Empty;
            if (title.Length > ScoresheetConsts.MaxTitleLength)
            {
                throw new BusinessException(FlexErrorCodes.ScoresheetTitleTooLong)
                    .WithData("maxLength", ScoresheetConsts.MaxTitleLength);
            }

            Title = title;
            return this;
        }

        public Scoresheet AddSection(ScoresheetSection section)
        {
            if (Sections.Any(s => s.Name.Equals(section.Name, StringComparison.CurrentCultureIgnoreCase)))
            {
                throw new UserFriendlyException("Section names must be unique");
            }
            section.ScoresheetId = this.Id;
            Sections.Add(section);
            return this;
        }

        public Scoresheet UpdateSectionName(string name, string newName)
        {
            var section = Sections.FirstOrDefault(s => s.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));

            if (section != null)
            {
                var sectionByNewName = Sections.FirstOrDefault(s => s.Name.Equals(newName, StringComparison.CurrentCultureIgnoreCase));

                if (sectionByNewName != null)
                {
                    throw new BusinessException(FlexErrorCodes.DuplicateSectionName).WithData("duplicateName", newName);
                }

                section.SetName(newName);
            }

            return this;
        }

        public Scoresheet DeleteSection(string name)
        {
            var section = Sections.FirstOrDefault(s => s.Name == name);
            if (section != null)
            {
                Sections.Remove(section);
            }
            return this;
        }

        public Scoresheet IncreaseVersion()
        {
            Version++;
            return this;
        }

        public Scoresheet SetArchived(bool archived)
        {
            IsArchived = archived;
            return this;
        }

        public Scoresheet SetName(string name)
        {
            name ??= string.Empty;
            if (name.Length > ScoresheetConsts.MaxNameLength)
            {
                throw new BusinessException(FlexErrorCodes.ScoresheetNameTooLong)
                    .WithData("maxLength", ScoresheetConsts.MaxNameLength);
            }

            this.Name = name;
            return this;
        }

        public Scoresheet UpdateSection(ScoresheetSection section, string name)
        {
            section.SetName(name);
            return this;
        }

        internal Scoresheet CloneSection(ScoresheetSection clonedSection)
        {
            Sections.Add(clonedSection);
            return this;
        }

        public Scoresheet SetReportingFields(string keys, string columns, string reportViewName)
        {
            ReportColumns = columns;
            ReportViewName = reportViewName;
            ReportKeys = keys;

            return this;
        }
    }
}
