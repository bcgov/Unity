using System;
using System.Text.Json.Serialization;
using Unity.Flex.Worksheets;

namespace Unity.GrantManager.GrantApplications;

public class UpdateProjectInfoDto : CustomDataFieldDto
{
    public Guid? ApplicationId { get; set; }
    public string? ProjectSummary { get; set; }
    public string? ProjectName { get; set; }
    public decimal? RequestedAmount { get; set; }
    public decimal? TotalProjectBudget { get; set; }
    public DateTime? ProjectStartDate { get; set; }
    public DateTime? ProjectEndDate { get; set; }

    [JsonIgnore] // Calculated Property
    public double? PercentageTotalProjectBudget { get; set; }
    public decimal? ProjectFundingTotal { get; set; }
    public string? Community { get; set; }
    public int? CommunityPopulation { get; set; }
    public string? Acquisition { get; set; }
    public string? Forestry { get; set; }
    public string? ForestryFocus { get; set; }
    public string? Sector { get; set; }
    public string? SubSector { get; set; }
    public string? ElectoralDistrict { get; set; }
    public string? EconomicRegion { get; set; }
    public string? RegionalDistrict { get; set; }
    public string? ContactName { get; set; }
    public string? ContactTitle { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactBusinessPhone { get; set; }
    public string? ContactCellPhone { get; set; }
    public string? Contact2Name { get; set; }
    public string? Contact2Title { get; set; }
    public string? Contact2Email { get; set; }
    public string? Contact2BusinessPhone { get; set; }
    public string? Contact2CellPhone { get; set; }
    public string? Place { get; set; }
}
