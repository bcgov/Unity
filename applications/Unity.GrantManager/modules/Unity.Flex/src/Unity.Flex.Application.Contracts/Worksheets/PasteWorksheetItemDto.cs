using System;
using System.ComponentModel.DataAnnotations;

namespace Unity.Flex.Worksheets
{
    [Serializable]
    public class PasteWorksheetItemDto
    {
        [EnumDataType(typeof(WorksheetItemType))]
        public WorksheetItemType ItemType { get; set; }

        public Guid SourceId { get; set; }

        /// <summary>
        /// True to move the source item, false to copy it.
        /// </summary>
        public bool IsCut { get; set; }

        /// <summary>
        /// The section that receives a field. Not used when pasting a section.
        /// </summary>
        public Guid? TargetSectionId { get; set; }

        /// <summary>
        /// The field or section to paste below. When it is empty or no longer there, the item goes last.
        /// </summary>
        public Guid? AfterItemId { get; set; }
    }

    public enum WorksheetItemType
    {
        Field = 0,
        Section = 1
    }
}
