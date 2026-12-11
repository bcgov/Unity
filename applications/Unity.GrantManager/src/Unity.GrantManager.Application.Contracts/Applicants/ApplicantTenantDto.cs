using System;

namespace Unity.GrantManager.Applicants
{
    public class ApplicantTenantDto
    {
        public Guid TenantId { get; set; }
        public string TenantName { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? DefaultFromAddress { get; set; }
        public string? MultipleIdentitiesMessageHtml { get; set; }
    }
}
