using System;
using System.Collections.Generic;

namespace Unity.Flex.Worksheets
{
    /// <summary>
    /// The editable content of a worksheet at one moment. Sections and fields are listed in display order.
    /// </summary>
    [Serializable]
    public class WorksheetSnapshotDto
    {
        public string Title { get; set; } = string.Empty;
        public List<WorksheetSectionSnapshotDto> Sections { get; set; } = [];

        /// <summary>
        /// Identifies the content, so a restore can detect that the worksheet has changed since.
        /// </summary>
        public string Hash { get; set; } = string.Empty;
    }

    [Serializable]
    public class WorksheetSectionSnapshotDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Definition { get; set; }
        public List<CustomFieldSnapshotDto> Fields { get; set; } = [];
    }

    [Serializable]
    public class CustomFieldSnapshotDto
    {
        public Guid Id { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public CustomFieldType Type { get; set; }
        public bool Enabled { get; set; } = true;
        public string Definition { get; set; } = "{}";
    }
}
