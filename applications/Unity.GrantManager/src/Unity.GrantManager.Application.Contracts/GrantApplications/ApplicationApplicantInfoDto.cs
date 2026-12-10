using System;
using System.Collections.Generic;

namespace Unity.GrantManager.GrantApplications;

[Serializable]
public class ApplicationApplicantInfoDto : GrantApplicationApplicantDto
{
    public Guid ApplicantId { get; set; }
    public string ContactName { get; set; } = string.Empty;
    public string ContactTitle { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;
    public string ContactBusinessPhone { get; set; } = string.Empty;
    public string ContactCellPhone { get; set; } = string.Empty;
    public string OrganizationName { get; set; } = string.Empty;
    public string Contact2Name { get; set; } = string.Empty;
    public string Contact2Title { get; set; } = string.Empty;
    public string Contact2Email { get; set; } = string.Empty;
    public string Contact2BusinessPhone { get; set; } = string.Empty;
    public string Contact2CellPhone { get; set; } = string.Empty;
    public string ApplicationReferenceNo { get; set; } = string.Empty;
    public string ApplicationStatus { get; set; } = string.Empty;
    public bool ExternalStatusVisibility { get; set; } = false;
    public GrantApplicationState ApplicationStatusCode { get; set; }
    public List<ApplicantAddressDto> ApplicantAddresses { get; set; } = [];
    public Guid ApplicationFormId { get; set; }
    public string NonRegOrgName { get; set; } = string.Empty;
    public new string BusinessNumber { get; set; } = string.Empty;
}
