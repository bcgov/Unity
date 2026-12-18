using System;
using System.ComponentModel.DataAnnotations;

namespace Unity.Flex.Scoresheets
{
    [Serializable]
    public class EditScoresheetDto
    {
        [MaxLength(ScoresheetConsts.MaxTitleLength)]
        public string Title { get; set; } = string.Empty;
        public string ActionType {  get; set; } = string.Empty;
    }
}
