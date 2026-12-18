using System;
using System.ComponentModel.DataAnnotations;

namespace Unity.Flex.Scoresheets
{
    [Serializable]
    public class CreateScoresheetDto
    {
        [MaxLength(ScoresheetConsts.MaxTitleLength)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(ScoresheetConsts.MaxNameLength)]
        public string Name { get; set; } = string.Empty;
    }
}
