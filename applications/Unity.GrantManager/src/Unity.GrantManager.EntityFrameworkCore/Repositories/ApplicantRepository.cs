using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.EntityFrameworkCore;
using Unity.Payments.Domain.Suppliers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Unity.GrantManager.Repositories
{
    [Dependency(ReplaceServices = true)]
    [ExposeServices(typeof(IApplicantRepository))]
#pragma warning disable CS8613 // Nullability of reference types in return type doesn't match implicitly implemented member.
    // This pattern is an implementation on top of ABP framework, will not change this
    public class ApplicantRepository : EfCoreRepository<GrantTenantDbContext, Applicant, Guid>, IApplicantRepository
#pragma warning restore CS8613 // Nullability of reference types in return type doesn't match implicitly implemented member.
    {
        public ApplicantRepository(IDbContextProvider<GrantTenantDbContext> dbContextProvider) : base(dbContextProvider)
            {
            }

        public async Task<List<Applicant>> GetUnmatchedApplicantsAsync()
        {
            var dbContext = await GetDbContextAsync();
            return await dbContext.Applicants
                .Where(x => x.MatchPercentage == null && !x.IsDeleted)
                .ToListAsync();
        }

        public async Task<Applicant?> GetByUnityApplicantIdAsync(string unityApplicantId)
        {
            var dbContext = await GetDbContextAsync();
            return await dbContext.Applicants.FirstOrDefaultAsync(x => x.UnityApplicantId == unityApplicantId && !x.IsDeleted && !x.IsDuplicated);
        }

        public async Task<Applicant?> GetByUnityApplicantNameAsync(string unityApplicantName)
        {
            string unityApplicantNameNormalized = unityApplicantName.Trim().ToLower();  // Normalize the input

            var dbContext = await GetDbContextAsync();
#pragma warning disable CA1862 // Use the 'StringComparison' method overloads to perform case-insensitive string comparisons
            // EF Core cannot translate StringComparison overloads to SQL, so we use ToLower() for database compatibility
            return await dbContext.Applicants
                .FirstOrDefaultAsync(a => a.ApplicantName != null &&
                                          a.ApplicantName.ToLower() == unityApplicantNameNormalized &&
                                          !a.IsDeleted &&
                                          !a.IsDuplicated);
#pragma warning restore CA1862 // Use the 'StringComparison' method overloads to perform case-insensitive string comparisons

        }
        public async Task<List<Applicant>> GetApplicantsWithUnityApplicantIdAsync()
        {
            var dbContext = await GetDbContextAsync();
            return await dbContext.Applicants
                .Where(x => x.UnityApplicantId != null && !x.IsDeleted && !x.IsDuplicated)
                .ToListAsync();
        }

        private const string ApplicantsTableName = "Applicants";
        private const string FiscalMonthColumnName = "FiscalMonth";
        private const string FiscalDayColumnName = "FiscalDay";
        private const string FiscalYearEndColumnName = "FiscalYearEnd";

        public async Task<FiscalYearEndRolloverResult> RollOverFiscalYearEndAsync()
        {
            var dbContext = await GetDbContextAsync();

            var missingColumns = await GetMissingColumnsAsync(
                dbContext, ApplicantsTableName, FiscalMonthColumnName, FiscalDayColumnName, FiscalYearEndColumnName);

            if (missingColumns.Count > 0)
            {
                return new FiscalYearEndRolloverResult { MissingColumns = missingColumns };
            }

            // Re-assigning FiscalDay to itself fires trg_applicants_fiscal_year_end,
            // which recomputes FiscalYearEnd using the current year.
            var rowsAffected = await dbContext.Database.ExecuteSqlRawAsync(
                $"""
                UPDATE "{ApplicantsTableName}"
                SET "{FiscalDayColumnName}" = "{FiscalDayColumnName}"
                WHERE "{FiscalMonthColumnName}" IS NOT NULL AND "{FiscalDayColumnName}" IS NOT NULL;
                """);

            return new FiscalYearEndRolloverResult { RowsAffected = rowsAffected };
        }

        private static async Task<List<string>> GetMissingColumnsAsync(
            GrantTenantDbContext dbContext, string tableName, params string[] columnNames)
        {
            var connection = dbContext.Database.GetDbConnection();
            await dbContext.Database.OpenConnectionAsync();

            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT column_name FROM information_schema.columns WHERE table_name = @tableName;
                    """;

                var tableNameParameter = command.CreateParameter();
                tableNameParameter.ParameterName = "tableName";
                tableNameParameter.Value = tableName;
                command.Parameters.Add(tableNameParameter);

                var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        existingColumns.Add(reader.GetString(0));
                    }
                }

                return [.. columnNames.Where(columnName => !existingColumns.Contains(columnName))];
            }
            finally
            {
                await dbContext.Database.CloseConnectionAsync();
            }
        }

        public async Task<JsonDocument> GetApplicantAutocompleteQueryAsync(string? applicantLookUpQuery)
        {
            if (string.IsNullOrWhiteSpace(applicantLookUpQuery))
            {
                // Return an empty JSON array if the query is null or only whitespace
                return JsonDocument.Parse("[]");
            }

            var dbContext = await GetDbContextAsync();
            var searchQuery = applicantLookUpQuery.ToLower();

            var applicants = await dbContext.Applicants
            .AsNoTracking()
            .Where(a => !a.IsDeleted && !a.IsDuplicated)
            .ToListAsync();

            var filtered = applicants
                .Where(a =>
                    (!string.IsNullOrEmpty(a.ApplicantName) && a.ApplicantName.Contains(searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(a.UnityApplicantId) && a.UnityApplicantId.Contains(searchQuery, StringComparison.OrdinalIgnoreCase))
                )
                .Take(10)
                .ToList();

            // Batch-fetch supplier data for the matched applicants
            var supplierIds = filtered
                .Where(a => a.SupplierId.HasValue)
                .Select(a => a.SupplierId!.Value)
                .Distinct()
                .ToList();

            Dictionary<Guid, (string? Number, string? Name, string? Status)> supplierMap = new();
            if (supplierIds.Count > 0)
            {
                var suppliers = await dbContext.Set<Supplier>()
                    .AsNoTracking()
                    .Where(s => supplierIds.Contains(s.Id) && !s.IsDeleted)
                    .Select(s => new { s.Id, s.Number, s.Name, s.Status })
                    .ToListAsync();
                supplierMap = suppliers.ToDictionary(s => s.Id, s => (s.Number, s.Name, s.Status));
            }

            var filteredApplicants = filtered.Select(a =>
            {
                supplierMap.TryGetValue(a.SupplierId ?? Guid.Empty, out var sup);
                return new
                {
                    a.Id,
                    a.ApplicantName,
                    a.OrgName,
                    a.OrgNumber,
                    a.NonRegOrgName,
                    a.OrganizationType,
                    a.ApproxNumberOfEmployees,
                    a.OrgStatus,
                    a.BusinessNumber,
                    a.IndigenousOrgInd,
                    a.Sector,
                    a.SubSector,
                    a.SectorSubSectorIndustryDesc,
                    a.FiscalDay,
                    a.FiscalMonth,
                    a.UnityApplicantId,
                    a.IsDuplicated,
                    SupplierId = a.SupplierId?.ToString(),
                    SupplierNumber = sup.Number,
                    SupplierName = sup.Name,
                    SupplierStatus = sup.Status
                };
            });

            var json = JsonSerializer.Serialize(filteredApplicants);
            return JsonDocument.Parse(json);
        }

        public async Task<List<ApplicantListRecord>> GetApplicantListRecordsAsync(IReadOnlyList<string>? requestedFields = null)
        {
            var records = await (await GetQueryableAsync())
                .AsNoTracking()
                .Where(a => !a.IsDeleted)
                .OrderByDescending(a => a.CreationTime)
                .Select(a => new ApplicantListRecord
                {
                    Id = a.Id,
                    ApplicantName = a.ApplicantName,
                    UnityApplicantId = a.UnityApplicantId,
                    OrgName = a.OrgName,
                    OrgNumber = a.OrgNumber,
                    OrgStatus = a.OrgStatus,
                    OrganizationType = a.OrganizationType,
                    Status = a.Status,
                    RedStop = a.RedStop,
                    NonRegisteredBusinessName = a.NonRegisteredBusinessName,
                    NonRegOrgName = a.NonRegOrgName,
                    Sector = a.Sector,
                    SubSector = a.SubSector,
                    ApproxNumberOfEmployees = a.ApproxNumberOfEmployees,
                    IndigenousOrgInd = a.IndigenousOrgInd,
                    SectorSubSectorIndustryDesc = a.SectorSubSectorIndustryDesc,
                    FiscalMonth = a.FiscalMonth,
                    BusinessNumber = a.BusinessNumber,
                    FiscalDay = a.FiscalDay,
                    StartedOperatingDate = a.StartedOperatingDate,
                    IsDuplicated = a.IsDuplicated,
                    CreationTime = a.CreationTime,
                    LastModificationTime = a.LastModificationTime,
                    FiscalYearEnd = a.FiscalYearEnd,
                    SupplierId = a.SupplierId
                })
                .ToListAsync();

            var dbContext = await GetDbContextAsync();
            var applicantIds = records.Select(record => record.Id).ToList();
            if (applicantIds.Count > 0)
            {
                var contactLinks = await dbContext.ContactLinks
                    .AsNoTracking()
                    .Where(link => link.RelatedEntityType == "Applicant"
                        && link.IsActive && applicantIds.Contains(link.RelatedEntityId))
                    .GroupBy(link => link.RelatedEntityId)
                    .Select(group => group.OrderBy(link => link.CreationTime).ThenBy(link => link.Id)
                        .Select(link => new { link.RelatedEntityId, link.Role, link.IsPrimary })
                        .First())
                    .ToDictionaryAsync(link => link.RelatedEntityId);

                foreach (var record in records)
                {
                    if (contactLinks.TryGetValue(record.Id, out var link))
                    {
                        record.ContactType = link.Role;
                        record.ContactIsPrimary = link.IsPrimary;
                    }
                }
            }

            var supplierIds = records
                .Where(record => record.SupplierId.HasValue)
                .Select(record => record.SupplierId!.Value)
                .Distinct()
                .ToList();
            if (supplierIds.Count == 0)
            {
                return records;
            }

            var suppliers = await dbContext.Set<Supplier>()
                .AsNoTracking()
                .Where(supplier => supplierIds.Contains(supplier.Id) && !supplier.IsDeleted)
                .ToDictionaryAsync(supplier => supplier.Id);

            foreach (var record in records.Where(record => record.SupplierId.HasValue))
            {
                if (!suppliers.TryGetValue(record.SupplierId!.Value, out var supplier))
                {
                    continue;
                }

                record.SupplierNumber = supplier.Number;
                record.SupplierName = supplier.Name;
                record.SupplierStatus = supplier.Status;
            }

            return records;
        }
    }
}
