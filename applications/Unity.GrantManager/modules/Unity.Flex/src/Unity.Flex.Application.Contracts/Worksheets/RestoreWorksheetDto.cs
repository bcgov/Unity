using System;
using System.ComponentModel.DataAnnotations;

namespace Unity.Flex.Worksheets
{
    [Serializable]
    public class RestoreWorksheetDto
    {
        [Required]
        public WorksheetSnapshotDto Snapshot { get; set; } = new();

        /// <summary>
        /// Hash of the content the caller expects to replace.
        /// </summary>
        [Required]
        public string ExpectedHash { get; set; } = string.Empty;
    }
}
