using System;

namespace Unity.Flex.Worksheets
{
    [Serializable]
    public class PasteWorksheetItemResultDto
    {
        public Guid ItemId { get; set; }
        public Guid SourceWorksheetId { get; set; }
    }
}
