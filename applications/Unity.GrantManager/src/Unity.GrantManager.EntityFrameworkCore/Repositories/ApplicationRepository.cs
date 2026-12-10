using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.EntityFrameworkCore;
using Unity.GrantManager.GrantApplications;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Unity.GrantManager.Repositories;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IApplicationRepository))]
public class ApplicationRepository
    : EfCoreRepository<GrantTenantDbContext, Application, Guid>,
      IApplicationRepository
{
    private static readonly TimeZoneInfo VancouverTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Vancouver");

    public ApplicationRepository(
        IDbContextProvider<GrantTenantDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    /// <summary>
    /// Converts Vancouver local date range to UTC range (inclusive)
    /// </summary>
    private static (DateTime? FromUtc, DateTime? ToUtc) ConvertToUtcRange(
        DateTime? fromLocal,
        DateTime? toLocal)
    {
        DateTime? fromUtc = null;
        DateTime? toUtc = null;

        if (fromLocal.HasValue)
        {
            var localFrom = DateTime.SpecifyKind(
                fromLocal.Value,
                DateTimeKind.Unspecified);

            fromUtc = TimeZoneInfo.ConvertTimeToUtc(
                localFrom,
                VancouverTimeZone);
        }

        if (toLocal.HasValue)
        {
            // End of local day (23:59:59.9999999)
            var localToEndOfDay = DateTime.SpecifyKind(
                toLocal.Value.Date.AddDays(1).AddTicks(-1),
                DateTimeKind.Unspecified);

            toUtc = TimeZoneInfo.ConvertTimeToUtc(
                localToEndOfDay,
                VancouverTimeZone);
        }

        return (fromUtc, toUtc);
    }

    private static readonly HashSet<string> ApplicantContactFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "contactName", "contactTitle", "contactEmail",
        "contactBusinessPhone", "contactCellPhone"
    };

    private static readonly HashSet<string> TagFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "applicationTag"
    };

    private static readonly HashSet<string> OwnerFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Owner"
    };

    private static readonly HashSet<string> ApplicationLinkFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "applicationLinks"
    };

    private static readonly HashSet<string> AssignmentFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "assignees"
    };


    private async Task<IQueryable<Application>> BuildBaseQueryAsync()
    {
        return (await GetQueryableAsync())
            .AsNoTracking()
            .AsSplitQuery()
            .Include(a => a.ApplicationForm)
            .Include(a => a.ApplicationStatus)
            .Include(a => a.Applicant)
            .Include(a => a.ApplicantAgent)
            .Include(a => a.ApplicationTags!)
                .ThenInclude(x => x.Tag)
            .Include(a => a.Owner)
            .Include(a => a.ApplicationLinks)
            .Include(a => a.ApplicationAssignments!)
                .ThenInclude(aa => aa.Assignee);
    }

    public async Task<Application> WithBasicDetailsAsync(Guid id)
    {
        var application = await (await GetQueryableAsync())
            .AsNoTracking()
            .Include(a => a.Applicant)
                .ThenInclude(a => a.ApplicantAddresses)
            .Include(a => a.ApplicantAgent)
            .Include(a => a.ApplicationStatus)
            .FirstAsync(a => a.Id == id);

        if (application.Applicant?.ApplicantAddresses != null)
        {
            application.Applicant.ApplicantAddresses =
                new Collection<ApplicantAddress>(
                    application.Applicant.ApplicantAddresses
                        .Where(addr => addr.ApplicationId == id)
                        .ToList());
        }

        return application;
    }

    public async Task<Application?> GetWithFullDetailsByIdAsync(Guid id)
    {
        return await (await GetQueryableAsync())
            .AsNoTracking()
            .Include(a => a.ApplicationStatus)
            .Include(a => a.ApplicationForm)
            .Include(a => a.ApplicationTags)
            .Include(a => a.Owner)
            .Include(a => a.ApplicationAssignments!)
                .ThenInclude(aa => aa.Assignee)
            .Include(a => a.Applicant)
            .Include(a => a.ApplicantAgent)
            .Include(a => a.ApplicationLinks)
            .FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Application>> GetListByIdsAsync(Guid[] ids)
    {
        return await (await GetQueryableAsync())
            .AsNoTracking()
            .Include(a => a.ApplicationStatus)
            .Include(a => a.Applicant)
            .Include(a => a.ApplicantAgent)
            .Include(a => a.ApplicationForm)
            .Where(a => ids.Contains(a.Id))
            .ToListAsync();
    }

    public override async Task<IQueryable<Application>> WithDetailsAsync()
    {
        return (await GetQueryableAsync()).IncludeDetails();
    }

    public async Task<long> GetCountAsync(
        DateTime? submittedFromDate,
        DateTime? submittedToDate)
    {
        // Dont use full query, run basic to just get count.
        var query = (await GetQueryableAsync()).AsNoTracking();
        var (fromUtc, toUtc) = ConvertToUtcRange(
            submittedFromDate,
            submittedToDate);

        if (fromUtc.HasValue)
            query = query.Where(a => a.SubmissionDate >= fromUtc.Value);

        if (toUtc.HasValue)
            query = query.Where(a => a.SubmissionDate <= toUtc.Value);

        return await query.LongCountAsync();
    }

    public async Task<List<Application>> WithFullDetailsAsync(
        int skipCount,
        int maxResultCount,
        string? sorting = null,
        DateTime? submittedFromDate = null,
        DateTime? submittedToDate = null,
        string? searchTerm = null)
    {
        var query = await BuildBaseQueryAsync();
        var (fromUtc, toUtc) = ConvertToUtcRange(
            submittedFromDate,
            submittedToDate);

        if (fromUtc.HasValue)
            query = query.Where(a => a.SubmissionDate >= fromUtc.Value);

        if (toUtc.HasValue)
            query = query.Where(a => a.SubmissionDate <= toUtc.Value);

        if (!string.IsNullOrWhiteSpace(searchTerm))
            query = query.Where(a =>
                a.ProjectName.Contains(searchTerm) ||
                a.ReferenceNo.Contains(searchTerm));

        query = ApplySorting(query, sorting);

        return await query
            .Skip(skipCount)
            .Take(maxResultCount)
            .ToListAsync();
    }

    public async Task<List<Application>> GetByApplicantIdAsync(Guid applicantId)
    {
        var query = await BuildBaseQueryAsync();

        return await query
            .Where(a => a.ApplicantId == applicantId)
            .OrderByDescending(a => a.SubmissionDate)
            .ToListAsync();
    }

    public async Task<bool> HasApplicationsByApplicantIdAsync(Guid applicantId)
    {
        var query = await GetQueryableAsync();
        return await query.AnyAsync(a => a.ApplicantId == applicantId);
    }

    public async Task<List<Application>> GetListForDateBasedNotificationsAsync(List<Guid> formIds, DateTime today)
    {
        var todayDateOnly = DateOnly.FromDateTime(today);

        var query = (await GetQueryableAsync())
            .AsNoTracking()
            .Include(a => a.Applicant)
            // ApplicationStatus and ApplicationForm back the {{status}} and {{category}} template tokens
            .Include(a => a.ApplicationStatus)
            .Include(a => a.ApplicationForm);

        return await query
            .Where(a => formIds.Contains(a.ApplicationFormId)
                && ((a.DueDate != null && a.DueDate <= today) ||
                    (a.ProjectStartDate != null && a.ProjectStartDate <= today) ||
                    (a.ProjectEndDate != null && a.ProjectEndDate <= today) ||
                    (a.NotificationDate != null && a.NotificationDate <= today) ||
                    (a.ContractExecutionDate != null && a.ContractExecutionDate <= today) ||
                    (a.Applicant != null && a.Applicant.FiscalYearEnd != null && a.Applicant.FiscalYearEnd <= todayDateOnly)))
            .ToListAsync();
    }

    public async Task<List<ApplicationListRecord>> GetApplicationListRecordsAsync(
        int skipCount,
        int maxResultCount,
        string? sorting = null,
        DateTime? submittedFromDate = null,
        DateTime? submittedToDate = null,
        string? searchTerm = null,
        IReadOnlyList<string>? requestedFields = null)
    {
        var fields = requestedFields != null
            ? new HashSet<string>(requestedFields, StringComparer.OrdinalIgnoreCase)
            : null; // null = all fields included

        bool includeTags = fields == null || fields.Overlaps(TagFields);
        bool includeAssignees = fields == null || fields.Overlaps(AssignmentFields);
        bool includeLinks = fields == null || fields.Overlaps(ApplicationLinkFields);
        bool includeContactType = fields == null || fields.Contains("contactType");
        bool includeContact2Type = fields == null || fields.Contains("contact2Type");
        bool includeApplicantContact = fields == null || fields.Overlaps(ApplicantContactFields) || includeContactType;
        bool includeOwner = fields == null || fields.Overlaps(OwnerFields);

        // Sorting is omitted: the DataTable operates in client-side mode and re-sorts locally.
        // skipCount/maxResultCount are not applied while the DataTable is in client-side mode.
        var query = (await GetQueryableAsync()).AsNoTracking();

        var (fromUtc, toUtc) = ConvertToUtcRange(submittedFromDate, submittedToDate);
        if (fromUtc.HasValue)
        {
            query = query.Where(a => a.SubmissionDate >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(a => a.SubmissionDate <= toUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(a =>
                a.ProjectName.Contains(searchTerm) ||
                a.ReferenceNo.Contains(searchTerm));
        }

        // Base query — always-required navigations only (ApplicationStatus, ApplicationForm, Applicant).
        var baseData = await query
            .Select(a => new
            {
                a.Id,
                a.ProjectName,
                a.ReferenceNo,
                a.RequestedAmount,
                a.TotalProjectBudget,
                a.EconomicRegion,
                a.City,
                a.ProposalDate,
                a.SubmissionDate,
                a.FinalDecisionDate,
                a.DueDate,
                a.NotificationDate,
                a.ProjectSummary,
                a.TotalScore,
                a.RecommendedAmount,
                a.ApprovedAmount,
                a.LikelihoodOfFunding,
                a.DueDiligenceStatus,
                a.SubStatus,
                a.DeclineRational,
                a.Notes,
                a.AssessmentResultStatus,
                a.AssessmentResultDate,
                a.ProjectStartDate,
                a.ProjectEndDate,
                a.PercentageTotalProjectBudget,
                a.ProjectFundingTotal,
                a.Community,
                a.CommunityPopulation,
                a.Acquisition,
                a.Forestry,
                a.ForestryFocus,
                a.ElectoralDistrict,
                a.ApplicantElectoralDistrict,
                a.Place,
                a.RegionalDistrict,
                a.OwnerId,
                a.DefaultSiteId,
                a.ContractNumber,
                a.ContractExecutionDate,
                a.RiskRanking,
                a.UnityApplicationId,
                Status = a.ApplicationStatus.InternalStatus, // ApplicationStatus (always joined)
                a.ExternalStatusVisibility,
                a.ApplicationStatus.ExternalStatus,
                a.ApplicationStatus.NotifiedStatus,
                Category = a.ApplicationForm.Category ?? string.Empty, // ApplicationForm (always joined)          
                a.ApplicantId,
                ApplicantName = a.Applicant.ApplicantName, // Applicant (always joined)
                ApplicantSupplierId = a.Applicant.SupplierId,
                ApplicantSector = a.Applicant.Sector,
                ApplicantSubSector = a.Applicant.SubSector,
                ApplicantOrgName = a.Applicant.OrgName,
                ApplicantNonRegOrgName = a.Applicant.NonRegOrgName,
                ApplicantOrganizationType = a.Applicant.OrganizationType,
                ApplicantOrgNumber = a.Applicant.OrgNumber,
                ApplicantOrgStatus = a.Applicant.OrgStatus,
                ApplicantBusinessNumber = a.Applicant.BusinessNumber,
                ApplicantApproxNumberOfEmployees = a.Applicant.ApproxNumberOfEmployees,
                ApplicantSectorSubSectorIndustryDesc = a.Applicant.SectorSubSectorIndustryDesc,
                ApplicantRedStop = a.Applicant.RedStop,
                ApplicantIndigenousOrgInd = a.Applicant.IndigenousOrgInd,
                ApplicantFiscalDay = a.Applicant.FiscalDay,
                ApplicantFiscalMonth = a.Applicant.FiscalMonth,
                ApplicantFiscalYearEnd = a.Applicant.FiscalYearEnd,
                ApplicantUnityApplicantId = a.Applicant.UnityApplicantId,
            })
            .ToListAsync();

        if (baseData.Count == 0)
        {
            return [];
        }

        var dbContext = await GetDbContextAsync();

        // Contact list columns continue to use their existing DTO shape, but read from ApplicationContact.
        var agentMap = new Dictionary<Guid, (string? Name, string? Title, string? Email, string? Phone, string? Phone2)>();
        if (includeApplicantContact)
        {
            var applicationIds = baseData.Select(a => a.Id).ToList();
            var contactData = await dbContext.ApplicationContacts
                .Where(c => applicationIds.Contains(c.ApplicationId)
                            && c.ContactType == ApplicationContactOptionList.ContactInformation)
                .Select(c => new
                {
                    c.ApplicationId,
                    Name = c.ContactName,
                    Title = c.ContactTitle,
                    Email = c.ContactEmail,
                    Phone = c.ContactWorkPhone,
                    Phone2 = c.ContactMobilePhone
                })
                .ToListAsync();

            agentMap = contactData
                .GroupBy(c => c.ApplicationId)
                .ToDictionary(
                    group => group.Key,
                    group =>
                    {
                        var contact = group.First();
                        return ((string?)contact.Name, contact.Title, contact.Email, contact.Phone, contact.Phone2);
                    });
        }

        var applicationIdsForContacts = baseData.Select(a => a.Id).ToList();
        var contact2Map = (await dbContext.ApplicationContacts
                .Where(c => applicationIdsForContacts.Contains(c.ApplicationId)
                            && c.ContactType == ApplicationContactOptionList.Contact2)
                .Select(c => new
                {
                    c.ApplicationId,
                    c.ContactName,
                    c.ContactTitle,
                    c.ContactEmail,
                    c.ContactWorkPhone,
                    c.ContactMobilePhone
                })
                .ToListAsync())
            .GroupBy(c => c.ApplicationId)
            .ToDictionary(group => group.Key, group => group.First());

        var roles = new Dictionary<(Guid ApplicantId, string? Name, string? Title, string? Email, string? Phone, string? Phone2), string?>();
        if (includeContactType || includeContact2Type)
        {
            var applicantIds = baseData.Select(a => a.ApplicantId).Distinct().ToList();
            var linkedContacts = await (
                from link in dbContext.ContactLinks
                join contact in dbContext.Contacts on link.ContactId equals contact.Id
                where applicantIds.Contains(link.RelatedEntityId)
                      && link.RelatedEntityType == "Applicant"
                      && link.IsActive
                orderby link.IsPrimary descending
                select new
                {
                    ApplicantId = link.RelatedEntityId,
                    contact.Name,
                    contact.Title,
                    contact.Email,
                    Phone = contact.WorkPhoneNumber,
                    Phone2 = contact.MobilePhoneNumber,
                    link.Role
                }).ToListAsync();

            foreach (var contact in linkedContacts)
            {
                roles.TryAdd((contact.ApplicantId, contact.Name, contact.Title, contact.Email, contact.Phone, contact.Phone2), contact.Role);
            }

            if (includeContactType)
            {
                var missingContactIds = applicationIdsForContacts.Where(id => !agentMap.ContainsKey(id)).ToList();
                if (missingContactIds.Count > 0)
                {
                    var agents = await dbContext.ApplicantAgents
                        .Where(a => a.ApplicationId.HasValue && missingContactIds.Contains(a.ApplicationId.Value))
                        .Select(a => new { a.ApplicationId, a.Name, a.Title, a.Email, a.Phone, a.Phone2 })
                        .ToListAsync();
                    foreach (var agent in agents)
                    {
                        agentMap[agent.ApplicationId!.Value] = (agent.Name, agent.Title, agent.Email, agent.Phone, agent.Phone2);
                    }
                }
            }
        }

        // Conditionally join Owner
        var ownerMap = new Dictionary<Guid, (Guid PersonId, string? FullName)>();
        if (includeOwner)
        {
            var ownerData = await query
                .Where(a => a.Owner != null)
                .Select(a => new { a.Id, OwnerId = a.Owner!.Id, OwnerFullName = a.Owner.FullName })
                .ToListAsync();

            ownerMap = ownerData.ToDictionary(
                x => x.Id,
                x => (x.OwnerId, (string?)x.OwnerFullName));
        }

        // matchingIds is kept as IQueryable<Guid> so EF Core translates it as a SQL subquery
        // (WHERE ApplicationId IN (SELECT Id FROM Applications WHERE ...)) rather than
        // binding thousands of individual GUID parameters.
        var matchingIds = query.Select(a => a.Id);

        // Conditionally join Tags
        var tagsLookup = Enumerable.Empty<ApplicationTagListItem>().ToLookup(t => Guid.Empty);
        if (includeTags)
        {
            var tags = await dbContext.Set<ApplicationTags>()
                .AsNoTracking()
                .Where(t => matchingIds.Contains(t.ApplicationId))
                .Select(t => new ApplicationTagListItem
                {
                    Id = t.Id,
                    ApplicationId = t.ApplicationId,
                    TagName = t.Tag != null ? t.Tag.Name : null,
                })
                .ToListAsync();

            tagsLookup = tags.ToLookup(t => t.ApplicationId);
        }

        // Conditionally join Assignments
        var assignmentsLookup = Enumerable.Empty<ApplicationAssignmentListItem>().ToLookup(aa => Guid.Empty);
        if (includeAssignees)
        {
            var assignments = await dbContext.Set<ApplicationAssignment>()
                .AsNoTracking()
                .Where(aa => matchingIds.Contains(aa.ApplicationId))
                .Select(aa => new ApplicationAssignmentListItem
                {
                    Id = aa.Id,
                    ApplicationId = aa.ApplicationId,
                    AssigneeId = aa.AssigneeId,
                    AssigneeName = aa.Assignee != null ? aa.Assignee.FullName : string.Empty,
                    Duty = aa.Duty,
                })
                .ToListAsync();

            assignmentsLookup = assignments.ToLookup(aa => aa.ApplicationId);
        }

        // Conditionally join Links
        var linksLookup = Enumerable.Empty<ApplicationLinkListItem>().ToLookup(l => Guid.Empty);
        if (includeLinks)
        {
            var links = await dbContext.Set<ApplicationLink>()
                .AsNoTracking()
                .Where(l => matchingIds.Contains(l.ApplicationId))
                .Select(l => new ApplicationLinkListItem
                {
                    Id = l.Id,
                    ApplicationId = l.ApplicationId,
                    LinkedApplicationId = l.LinkedApplicationId,
                    LinkType = l.LinkType,
                })
                .ToListAsync();

            linksLookup = links.ToLookup(l => l.ApplicationId);
        }

        return baseData
            .Select(a =>
            {
                agentMap.TryGetValue(a.Id, out var agent);
                contact2Map.TryGetValue(a.Id, out var contact2);
                roles.TryGetValue((a.ApplicantId, agent.Name, agent.Title, agent.Email, agent.Phone, agent.Phone2), out var contactRole);
                roles.TryGetValue((a.ApplicantId, contact2?.ContactName, contact2?.ContactTitle, contact2?.ContactEmail, contact2?.ContactWorkPhone, contact2?.ContactMobilePhone), out var contact2Role);
                ownerMap.TryGetValue(a.Id, out var owner);
                var hasOwner = includeOwner && ownerMap.ContainsKey(a.Id);

                return new ApplicationListRecord
                {
                    Id = a.Id,
                    ProjectName = a.ProjectName,
                    ReferenceNo = a.ReferenceNo,
                    RequestedAmount = a.RequestedAmount,
                    TotalProjectBudget = a.TotalProjectBudget,
                    EconomicRegion = a.EconomicRegion,
                    City = a.City,
                    ProposalDate = a.ProposalDate,
                    SubmissionDate = a.SubmissionDate,
                    FinalDecisionDate = a.FinalDecisionDate,
                    DueDate = a.DueDate,
                    NotificationDate = a.NotificationDate,
                    ProjectSummary = a.ProjectSummary,
                    TotalScore = a.TotalScore,
                    RecommendedAmount = a.RecommendedAmount,
                    ApprovedAmount = a.ApprovedAmount,
                    LikelihoodOfFunding = a.LikelihoodOfFunding,
                    DueDiligenceStatus = a.DueDiligenceStatus,
                    SubStatus = a.SubStatus,
                    DeclineRational = a.DeclineRational,
                    Notes = a.Notes,
                    AssessmentResultStatus = a.AssessmentResultStatus,
                    AssessmentResultDate = a.AssessmentResultDate,
                    ProjectStartDate = a.ProjectStartDate,
                    ProjectEndDate = a.ProjectEndDate,
                    PercentageTotalProjectBudget = a.PercentageTotalProjectBudget,
                    ProjectFundingTotal = a.ProjectFundingTotal,
                    Community = a.Community,
                    CommunityPopulation = a.CommunityPopulation,
                    Acquisition = a.Acquisition,
                    Forestry = a.Forestry,
                    ForestryFocus = a.ForestryFocus,
                    ElectoralDistrict = a.ElectoralDistrict,
                    ApplicantElectoralDistrict = a.ApplicantElectoralDistrict,
                    Place = a.Place,
                    RegionalDistrict = a.RegionalDistrict,
                    OwnerId = a.OwnerId,
                    DefaultSiteId = a.DefaultSiteId,
                    Contact2Type = includeContact2Type ? contact2Role : null,
                    Contact2Name = contact2?.ContactName,
                    Contact2Title = contact2?.ContactTitle,
                    Contact2Email = contact2?.ContactEmail,
                    Contact2BusinessPhone = contact2?.ContactWorkPhone,
                    Contact2CellPhone = contact2?.ContactMobilePhone,
                    ContractNumber = a.ContractNumber,
                    ContractExecutionDate = a.ContractExecutionDate,
                    RiskRanking = a.RiskRanking,
                    UnityApplicationId = a.UnityApplicationId,
                    Status = a.Status,
                    ExternalStatusVisibility = a.ExternalStatusVisibility,
                    ExternalStatus = a.ExternalStatus,
                    // For presentation, render as empty if unpublished
                    PublishedStatus = a.ExternalStatusVisibility
                        ? a.NotifiedStatus ?? a.ExternalStatus
                        : null,
                    Category = a.Category,
                    ApplicantId = a.ApplicantId,
                    ApplicantName = a.ApplicantName,
                    ApplicantSupplierId = a.ApplicantSupplierId,
                    ApplicantSector = a.ApplicantSector,
                    ApplicantSubSector = a.ApplicantSubSector,
                    ApplicantOrgName = a.ApplicantOrgName,
                    ApplicantNonRegOrgName = a.ApplicantNonRegOrgName,
                    ApplicantOrganizationType = a.ApplicantOrganizationType,
                    ApplicantOrgNumber = a.ApplicantOrgNumber,
                    ApplicantOrgStatus = a.ApplicantOrgStatus,
                    ApplicantBusinessNumber = a.ApplicantBusinessNumber,
                    ApplicantApproxNumberOfEmployees = a.ApplicantApproxNumberOfEmployees,
                    ApplicantSectorSubSectorIndustryDesc = a.ApplicantSectorSubSectorIndustryDesc,
                    ApplicantRedStop = a.ApplicantRedStop,
                    ApplicantIndigenousOrgInd = a.ApplicantIndigenousOrgInd,
                    ApplicantFiscalDay = a.ApplicantFiscalDay,
                    ApplicantFiscalMonth = a.ApplicantFiscalMonth,
                    ApplicantFiscalYearEnd = a.ApplicantFiscalYearEnd,
                    ApplicantUnityApplicantId = a.ApplicantUnityApplicantId,
                    ContactType = includeContactType ? contactRole : null,
                    ContactName = includeApplicantContact ? agent.Name : null,
                    ContactTitle = includeApplicantContact ? agent.Title : null,
                    ContactEmail = includeApplicantContact ? agent.Email : null,
                    ContactBusinessPhone = includeApplicantContact ? agent.Phone : null,
                    ContactCellPhone = includeApplicantContact ? agent.Phone2 : null,
                    OwnerPersonId = hasOwner ? owner.PersonId : (Guid?)null,
                    OwnerFullName = hasOwner ? owner.FullName : null,
                    Tags = includeTags ? tagsLookup[a.Id].ToList() : [],
                    Assignments = includeAssignees ? assignmentsLookup[a.Id].ToList() : [],
                    Links = includeLinks ? linksLookup[a.Id].ToList() : [],
                };
            })
            .ToList();
    }

    public async Task<List<Application>> GetApplicationsBySiteIdAsync(Guid siteId)
    {
        return await (await GetQueryableAsync())
            .AsNoTracking()
            .Where(a => a.DefaultSiteId == siteId)
            .ToListAsync();
    }

    private static IQueryable<Application> ApplySorting(
        IQueryable<Application> query,
        string? sorting)
    {
        if (string.IsNullOrWhiteSpace(sorting))
            return query.OrderBy(a => a.SubmissionDate);

        var sortingFields = sorting
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(f => f.Trim())
            .Where(f => !f.StartsWith("rowCount", StringComparison.OrdinalIgnoreCase))
            .Select(MapSortingField)
            .Where(f => f != null)
            .ToArray();

        if (sortingFields.Length > 0)
        {
            var sortingExpression = string.Join(",", sortingFields);
            try
            {
                return query.OrderBy(sortingExpression);
            }
            catch
            {
                return query.OrderBy(a => a.SubmissionDate);
            }
        }

        return query.OrderBy(a => a.SubmissionDate);
    }

    private static string? MapSortingField(string field)
    {
        if (field.StartsWith("status", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "status",
                "ApplicationStatus.InternalStatus",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("category", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "category",
                "ApplicationForm.Category",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("assignees", StringComparison.OrdinalIgnoreCase))
        {
            var parts = field.Split(' ', 2);
            return parts.Length == 2
                ? $"ApplicationAssignments.Count() {parts[1]}"
                : "ApplicationAssignments.Count()";
        }

        if (field.StartsWith("subStatusDisplayValue", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "subStatusDisplayValue",
                "SubStatus",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("applicationTag", StringComparison.OrdinalIgnoreCase))
        {
            var parts = field.Split(' ', 2);
            return parts.Length == 2
                ? $"ApplicationTags.FirstOrDefault().Text {parts[1]}"
                : "ApplicationTags.FirstOrDefault().Text";
        }

        if (field.StartsWith("organizationType", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "organizationType",
                "Applicant.OrganizationType",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("organizationName", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "organizationName",
                "Applicant.OrgName",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("businessNumber", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "businessNumber",
                "Applicant.BusinessNumber",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("contactName", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "contactName",
                "ApplicantAgent.Name",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("contactTitle", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "contactTitle",
                "ApplicantAgent.Title",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("contactEmail", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "contactEmail",
                "ApplicantAgent.Email",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("contactBusinessPhone", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "contactBusinessPhone",
                "ApplicantAgent.Phone",
                StringComparison.OrdinalIgnoreCase);

        if (field.StartsWith("contactCellPhone", StringComparison.OrdinalIgnoreCase))
            return field.Replace(
                "contactCellPhone",
                "ApplicantAgent.Phone2",
                StringComparison.OrdinalIgnoreCase);

        return field;
    }
}
