using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Unity.GrantManager.Applications;
using Unity.GrantManager.EntityFrameworkCore;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Identity;
using Unity.Modules.Shared.Specializations;
using Unity.TenantManagement;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.GrantManager.TenantManagement;

public class GrantManagerOnboardingApplicationProviderTests : GrantManagerApplicationTestBase
{
    private readonly IOnboardingApplicationProvider _provider;
    private readonly IRepository<Application, Guid> _applicationRepository;
    private readonly IRepository<ApplicationForm, Guid> _applicationFormRepository;
    private readonly IRepository<ApplicationFormVersion, Guid> _applicationFormVersionRepository;
    private readonly IRepository<ApplicationStatus, Guid> _applicationStatusRepository;
    private readonly IRepository<Applicant, Guid> _applicantRepository;
    private readonly IRepository<Person, Guid> _personRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public GrantManagerOnboardingApplicationProviderTests(ITestOutputHelper outputHelper) : base(outputHelper)
    {
        _provider = GetRequiredService<IOnboardingApplicationProvider>();
        _applicationRepository = GetRequiredService<IRepository<Application, Guid>>();
        _applicationFormRepository = GetRequiredService<IRepository<ApplicationForm, Guid>>();
        _applicationFormVersionRepository = GetRequiredService<IRepository<ApplicationFormVersion, Guid>>();
        _applicationStatusRepository = GetRequiredService<IRepository<ApplicationStatus, Guid>>();
        _applicantRepository = GetRequiredService<IRepository<Applicant, Guid>>();
        _personRepository = GetRequiredService<IRepository<Person, Guid>>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
        _featureChecker!.IsEnabledAsync(SpecializationConsts.Onboarding).Returns(true);
    }

    private async Task<Guid> CreateFormAsync(string category)
    {
        var form = await _applicationFormRepository.InsertAsync(new ApplicationForm
        {
            IntakeId = GrantManagerTestData.Intake1_Id,
            ApplicationFormName = "Onboarding Provider Test Form",
            Category = category
        }, autoSave: true);
        return form.Id;
    }

    private async Task<Guid> CreateFormVersionAsync(
        Guid applicationFormId, int? version, bool published, string? submissionHeaderMapping = null) =>
        (await _applicationFormVersionRepository.InsertAsync(new ApplicationFormVersion
        {
            ApplicationFormId = applicationFormId,
            Version = version,
            Published = published,
            SubmissionHeaderMapping = submissionHeaderMapping
        }, autoSave: true)).Id;

    private async Task<Guid> CreateStatusAsync(string internalStatus, GrantApplicationState statusCode) =>
        (await _applicationStatusRepository.InsertAsync(new ApplicationStatus
        {
            InternalStatus = internalStatus,
            ExternalStatus = internalStatus,
            StatusCode = statusCode
        }, autoSave: true)).Id;

    private async Task<Guid> CreateApplicantAsync(string applicantName) =>
        (await _applicantRepository.InsertAsync(new Applicant
        {
            ApplicantName = applicantName
        }, autoSave: true)).Id;

    private async Task<Application> CreateApplicationAsync(
        Guid applicationFormId, Guid applicationStatusId, string referenceNo, DateTime submissionDate,
        Guid? applicantId = null, string? projectName = null, decimal? requestedAmount = null) =>
        await _applicationRepository.InsertAsync(new Application
        {
            ApplicationFormId = applicationFormId,
            ApplicationStatusId = applicationStatusId,
            ApplicantId = applicantId ?? GrantManagerTestData.Applicant1_Id,
            ReferenceNo = referenceNo,
            SubmissionDate = submissionDate,
            ProjectName = projectName ?? string.Empty,
            RequestedAmount = requestedAmount ?? 0
        }, autoSave: true);

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_NoSorting_DefaultsToSubmissionDateDescending()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var older = await CreateApplicationAsync(formId, statusId, "REF-OLD", new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = await CreateApplicationAsync(formId, statusId, "REF-NEW", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category);

        result.Items[0].Id.ShouldBe(newer.Id);
        result.Items[1].Id.ShouldBe(older.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_UnknownSortField_FallsBackToSubmissionDateDescending()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.WITHDRAWN);

        var older = await CreateApplicationAsync(formId, statusId, "REF-OLD", new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = await CreateApplicationAsync(formId, statusId, "REF-NEW", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: "notAField asc", category: category);

        result.Items[0].Id.ShouldBe(newer.Id);
        result.Items[1].Id.ShouldBe(older.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_StaticColumnFilters_AreCaseInsensitive()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var approvedStatusId = await CreateStatusAsync("Approved", GrantApplicationState.ON_HOLD);
        var rejectedStatusId = await CreateStatusAsync("Rejected", GrantApplicationState.DEFER);

        var approved = await CreateApplicationAsync(formId, approvedStatusId, "REF-A", DateTime.UtcNow);
        await CreateApplicationAsync(formId, rejectedStatusId, "REF-B", DateTime.UtcNow);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            staticColumnFilters: [new ColumnFilterDto { Name = "status", Value = "APPROVED" }]);

        result.TotalCount.ShouldBe(1);
        result.Items[0].Id.ShouldBe(approved.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_EmptyDynamicColumnMatchIds_ShortCircuitsToZeroResults()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.GRANT_APPROVED);
        await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            dynamicColumnMatchIds: []);

        result.TotalCount.ShouldBe(0);
        result.Items.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_GlobalFilter_OrsStaticFieldMatchWithPrecomputedWorksheetMatchIds()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.GRANT_NOT_APPROVED);

        // Matches via static ReferenceNo field
        var staticMatch = await CreateApplicationAsync(formId, statusId, "ZEBRA-MATCH", DateTime.UtcNow);
        // Doesn't match any static field, but is in the pre-computed worksheet match set
        var worksheetMatch = await CreateApplicationAsync(formId, statusId, "REF-OTHER", DateTime.UtcNow);
        // Matches neither
        await CreateApplicationAsync(formId, statusId, "REF-EXCLUDED", DateTime.UtcNow);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            filter: "ZEBRA",
            globalDynamicMatchIds: [worksheetMatch.Id]);

        result.TotalCount.ShouldBe(2);
        result.Items.ShouldContain(i => i.Id == staticMatch.Id);
        result.Items.ShouldContain(i => i.Id == worksheetMatch.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFormVersionIdsAsync_IncludesEveryVersion_PerForm_RegardlessOfPublishedFlag()
    {
        // CHEFS sync auto-unpublishes a form's previous version the moment a new one is
        // published, so in practice only one version is ever Published==true at a time. Column
        // discovery must not filter on that flag or it would silently drop every prior version's
        // mappings — see GetFormVersionsAsync.
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var oldUnpublished = await CreateFormVersionAsync(formId, version: 1, published: false);
        var currentPublished = await CreateFormVersionAsync(formId, version: 2, published: true);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetFormVersionIdsAsync(category);

        result.ShouldBe([oldUnpublished, currentPublished], ignoreOrder: true);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFormVersionIdsAsync_FormWithNoVersions_IsExcluded()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        await CreateFormAsync(category);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetFormVersionIdsAsync(category);

        result.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFormVersionIdsAsync_UnknownCategory_ReturnsEmpty()
    {
        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetFormVersionIdsAsync($"OnboardingTest-{Guid.NewGuid()}");

        result.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetMappedCoreFieldColumnsAsync_ReturnsOnlyFieldsWithASubmissionHeaderMapping()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ProjectName": "projectName", "RequestedAmount": "requestedAmount"}""");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetMappedCoreFieldColumnsAsync(category);

        result.Select(c => c.Key).ShouldBe(["ProjectName", "RequestedAmount"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("Contact2Name")]
    [InlineData("Contact2FullName")]
    [InlineData("SigningAuthorityFullName")]
    public async Task GetMappedCoreFieldColumnsAsync_ShowsContactTwoNameForExistingMappings(string key)
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: $"{{\"{key}\":\"name\"}}");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetMappedCoreFieldColumnsAsync(category);
        result.Select(c => c.Key).ShouldBe(["Contact2Name"]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetMappedCoreFieldColumnsAsync_CombinesMappingsAcrossAllVersions()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        // The older version got auto-unpublished when v2 went live (CHEFS sync behavior), and
        // it maps a different core field than the current published version. Both should still
        // surface — columns are combined by key across every version, published or not.
        await CreateFormVersionAsync(formId, version: 1, published: false,
            submissionHeaderMapping: """{"ProjectName": "projectName"}""");
        await CreateFormVersionAsync(formId, version: 2, published: true,
            submissionHeaderMapping: """{"RequestedAmount": "requestedAmount"}""");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetMappedCoreFieldColumnsAsync(category);

        result.Select(c => c.Key).ShouldBe(["ProjectName", "RequestedAmount"], ignoreOrder: true);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetMappedCoreFieldColumnsAsync_FieldNotInRegistry_IsExcluded()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        // TotalScore is grant-assessment workflow state, intentionally never added to the
        // onboarding core-field registry — see OnboardingCoreFieldRegistry header comment.
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"TotalScore": "totalScore"}""");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetMappedCoreFieldColumnsAsync(category);

        result.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetMappedCoreFieldColumnsAsync_IncludesApplicationContactEmail()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ContactEmail": "contactEmail"}""");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetMappedCoreFieldColumnsAsync(category);

        result.Select(c => c.Key).ShouldBe(["ContactEmail"]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAndById_PopulateContactEmail_FromApplicationContact()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ContactEmail": "contactEmail"}""");
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var withContact = await CreateApplicationAsync(formId, statusId, "REF-CONTACT", DateTime.UtcNow);
        var applicationContactRepository = GetRequiredService<IRepository<ApplicationContact, Guid>>();
        await applicationContactRepository.InsertAsync(new ApplicationContact
        {
            ApplicationId = withContact.Id,
            ContactType = ApplicationContactOptionList.ContactInformation,
            ContactName = "Jane Contact",
            ContactEmail = "jane.contact@example.com"
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var withoutContact = await CreateApplicationAsync(formId, statusId, "REF-NO-CONTACT", DateTime.UtcNow);

        using var uow = _unitOfWorkManager.Begin();

        var paged = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category);
        paged.Items.First(i => i.Id == withContact.Id).CoreFieldValues["ContactEmail"].ShouldBe("jane.contact@example.com");
        paged.Items.First(i => i.Id == withoutContact.Id).CoreFieldValues["ContactEmail"].ShouldBeNull();

        var byId = await _provider.GetByIdAsync(withContact.Id);
        byId!.CoreFieldValues["ContactEmail"].ShouldBe("jane.contact@example.com");

        var byIdNoContact = await _provider.GetByIdAsync(withoutContact.Id);
        byIdNoContact!.CoreFieldValues["ContactEmail"].ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ContactTwoFields_UseTheTypedApplicationContactForDisplayAndFiltering()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"Contact2Email":"email","Contact2Phone":"phone","Contact2Phone2":"mobile"}""");
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);
        var application = await CreateApplicationAsync(formId, statusId, "REF-CONTACT2", DateTime.UtcNow);
        var contacts = GetRequiredService<IRepository<ApplicationContact, Guid>>();
        await contacts.InsertAsync(new ApplicationContact
        {
            ApplicationId = application.Id,
            ContactType = ApplicationContactOptionList.ContactInformation,
            ContactName = "Contact One",
            ContactEmail = "one@example.com"
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        await contacts.InsertAsync(new ApplicationContact
        {
            ApplicationId = application.Id,
            ContactType = ApplicationContactOptionList.Contact2,
            ContactName = "Contact Two",
            ContactEmail = "two@example.com",
            ContactWorkPhone = "555-0101",
            ContactMobilePhone = "555-0102"
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var other = await CreateApplicationAsync(formId, statusId, "REF-OTHER", DateTime.UtcNow.AddMinutes(1));
        await contacts.InsertAsync(new ApplicationContact
        {
            ApplicationId = other.Id,
            ContactType = ApplicationContactOptionList.Contact2,
            ContactName = "Other",
            ContactEmail = "alpha@example.com"
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, "Contact2Email asc", category,
            staticColumnFilters: [new ColumnFilterDto { Name = "Contact2Email", Value = "two@" }]);
        result.TotalCount.ShouldBe(1);
        result.Items.Single().Id.ShouldBe(application.Id);
        result.Items.Single().CoreFieldValues["Contact2Email"].ShouldBe("two@example.com");
        result.Items.Single().CoreFieldValues["Contact2Phone"].ShouldBe("555-0101");
        result.Items.Single().CoreFieldValues["Contact2Phone2"].ShouldBe("555-0102");

        var sorted = await _provider.GetPagedListAsync(0, 10, "Contact2Email desc", category);
        sorted.Items.Select(item => item.Id).ShouldBe([application.Id, other.Id]);
    }

    [Fact]
    public void ContactTwoFields_FilterAndSortTranslateToPostgreSql()
    {
        var options = new DbContextOptionsBuilder<GrantTenantDbContext>()
            .UseNpgsql("Host=localhost;Database=metadata_only;Username=metadata_only")
            .Options;
        using var context = new GrantTenantDbContext(options);
        var fields = OnboardingCoreFieldRegistry.Fields.Where(f => f.Key.StartsWith("Contact2", StringComparison.Ordinal));

        foreach (var field in fields)
        {
            field.SortExpression.ShouldNotBeNull();
            var sql = context.Applications.IgnoreQueryFilters()
                .Where($"{field.EfPath} != null && {field.EfPath}.ToLower().Contains(@0)", "test")
                .OrderBy(field.SortExpression)
                .ToQueryString();

            sql.ShouldContain("\"ApplicationContact\"");
            sql.ShouldContain("ORDER BY");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAndById_PopulateCoreFieldValues_ForMappedFields()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ProjectName": "projectName"}""");
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);
        var applicantId = await CreateApplicantAsync("Test Applicant");

        var application = await CreateApplicationAsync(formId, statusId, "REF-CORE", DateTime.UtcNow,
            applicantId: applicantId, projectName: "Bridge Repair", requestedAmount: 5000m);

        using var uow = _unitOfWorkManager.Begin();

        var paged = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category);
        paged.Items[0].CoreFieldValues.ShouldContainKey("ProjectName");
        paged.Items[0].CoreFieldValues["ProjectName"].ShouldBe("Bridge Repair");
        paged.Items[0].CoreFieldValues.ShouldNotContainKey("RequestedAmount"); // not mapped for this form

        var byId = await _provider.GetByIdAsync(application.Id);
        byId!.CoreFieldValues["ProjectName"].ShouldBe("Bridge Repair");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_SortsByCoreField()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var bravo = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, projectName: "Bravo Project");
        var alpha = await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow, projectName: "Alpha Project");

        using var uow = _unitOfWorkManager.Begin();

        var ascending = await _provider.GetPagedListAsync(0, 10, sorting: "ProjectName ASC", category: category);
        ascending.Items[0].Id.ShouldBe(alpha.Id);
        ascending.Items[1].Id.ShouldBe(bravo.Id);

        var descending = await _provider.GetPagedListAsync(0, 10, sorting: "ProjectName DESC", category: category);
        descending.Items[0].Id.ShouldBe(bravo.Id);
        descending.Items[1].Id.ShouldBe(alpha.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_SortsByApplicantBackedCoreField()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var zooApplicantId = await CreateApplicantAsync("Zoo Org");
        var acmeApplicantId = await CreateApplicantAsync("Acme Org");

        var zoo = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, applicantId: zooApplicantId);
        var acme = await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow, applicantId: acmeApplicantId);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: "ApplicantName ASC", category: category);

        result.Items[0].Id.ShouldBe(acme.Id);
        result.Items[1].Id.ShouldBe(zoo.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_FiltersByCoreFieldContains()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var matching = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, projectName: "Bridge Repair");
        await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow, projectName: "Road Resurfacing");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            staticColumnFilters: [new ColumnFilterDto { Name = "ProjectName", Value = "bridge" }]);

        result.TotalCount.ShouldBe(1);
        result.Items[0].Id.ShouldBe(matching.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_FiltersByNonTextCoreField_HasNoEffect()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);
        await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, requestedAmount: 5000m);

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            staticColumnFilters: [new ColumnFilterDto { Name = "RequestedAmount", Value = "5000" }]);

        // Currency/Number fields aren't text-filterable yet — the filter is a no-op rather than an error.
        result.TotalCount.ShouldBe(1);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_GlobalFilter_MatchesMappedCoreFieldValue()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ProjectName": "projectName"}""");
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var matching = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, projectName: "Bridge Repair");
        await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow, projectName: "Road Resurfacing");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category, filter: "bridge");

        result.TotalCount.ShouldBe(1);
        result.Items[0].Id.ShouldBe(matching.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_GlobalFilter_UnmappedCoreField_DoesNotMatch()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true); // no SubmissionHeaderMapping
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);
        await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, projectName: "Bridge Repair");

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category, filter: "bridge");

        result.TotalCount.ShouldBe(0);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_GlobalFilter_CombinesCoreFieldMatchesWithPrecomputedWorksheetMatchIds()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        await CreateFormVersionAsync(formId, version: 1, published: true,
            submissionHeaderMapping: """{"ProjectName": "projectName"}""");
        var statusId = await CreateStatusAsync("Submitted", GrantApplicationState.ASSIGNED);

        var coreMatch = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow, projectName: "Bridge Repair");
        var worksheetMatch = await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow);
        await CreateApplicationAsync(formId, statusId, "REF-C", DateTime.UtcNow); // matches neither

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category,
            filter: "bridge",
            globalDynamicMatchIds: [worksheetMatch.Id]);

        result.TotalCount.ShouldBe(2);
        result.Items.ShouldContain(i => i.Id == coreMatch.Id);
        result.Items.ShouldContain(i => i.Id == worksheetMatch.Id);
    }

    private async Task<Guid> CreatePersonAsync(string fullName) =>
        (await _personRepository.InsertAsync(new Person
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            OidcSub = Guid.NewGuid().ToString()
        }, autoSave: true)).Id;

    // The grant workflow's "assigning moves SUBMITTED to ASSIGNED" rule must not apply here, so
    // these tests start from a real SUBMITTED status.
    private async Task<Guid> GetSubmittedStatusIdAsync()
    {
        using var uow = _unitOfWorkManager.Begin();
        var existing = await _applicationStatusRepository.FindAsync(s => s.StatusCode == GrantApplicationState.SUBMITTED);
        var statusId = existing?.Id ?? await CreateStatusAsync("Submitted", GrantApplicationState.SUBMITTED);
        await uow.CompleteAsync();
        return statusId;
    }

    private async Task SetAssignmentAsync(List<Guid> applicationIds, Guid? ownerId, params (Guid Id, string? Role)[] assignees)
    {
        using var uow = _unitOfWorkManager.Begin();
        await _provider.SetAssignmentAsync(new OnboardingAssignmentInputDto
        {
            ApplicationIds = applicationIds,
            OwnerId = ownerId,
            Assignees = assignees.Select(a => new OnboardingAssigneeInputDto { AssigneeId = a.Id, Role = a.Role }).ToList()
        });
        await uow.CompleteAsync();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SetAssignmentAsync_Should_Apply_Same_Values_To_All_Selected_And_Keep_Status()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await GetSubmittedStatusIdAsync();
        var first = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow);
        var second = await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow);
        var unselected = await CreateApplicationAsync(formId, statusId, "REF-C", DateTime.UtcNow);
        var ownerId = await CreatePersonAsync("Olivia Owner");
        var janeId = await CreatePersonAsync("Jane Smith");
        var alexId = await CreatePersonAsync("Alex Chen");

        await SetAssignmentAsync([first.Id, second.Id], ownerId, (janeId, " Reviewer "), (alexId, null));

        using var uow = _unitOfWorkManager.Begin();
        var result = await _provider.GetPagedListAsync(0, 10, sorting: null, category: category);

        foreach (var id in new[] { first.Id, second.Id })
        {
            var record = result.Items.Single(i => i.Id == id);
            record.OwnerId.ShouldBe(ownerId);
            record.OwnerName.ShouldBe("Olivia Owner");
            record.Assignees.Select(a => (a.Name, a.Role)).ShouldBe([("Alex Chen", null), ("Jane Smith", "Reviewer")]);
            record.Status.ShouldBe(result.Items.Single(i => i.Id == unselected.Id).Status);
        }

        var untouched = result.Items.Single(i => i.Id == unselected.Id);
        untouched.OwnerName.ShouldBeNull();
        untouched.Assignees.ShouldBeEmpty();

        var reloaded = await _applicationRepository.GetAsync(first.Id, cancellationToken: TestContext.Current.CancellationToken);
        reloaded.ApplicationStatusId.ShouldBe(statusId);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SetAssignmentAsync_Should_Replace_Previous_Values()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await GetSubmittedStatusIdAsync();
        var application = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow);
        var ownerId = await CreatePersonAsync("Olivia Owner");
        var keptId = await CreatePersonAsync("Kept Person");
        var removedId = await CreatePersonAsync("Removed Person");

        await SetAssignmentAsync([application.Id], ownerId, (keptId, "Old Role"), (removedId, "Gone"));
        await SetAssignmentAsync([application.Id], null, (keptId, "New Role"));

        using var uow = _unitOfWorkManager.Begin();
        var record = await _provider.GetByIdAsync(application.Id);

        record.ShouldNotBeNull();
        record.OwnerId.ShouldBeNull();
        record.Assignees.Count.ShouldBe(1);
        record.Assignees[0].AssigneeId.ShouldBe(keptId);
        record.Assignees[0].Role.ShouldBe("New Role");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SetAssignmentAsync_Should_Reject_And_Change_Nothing_Outside_Onboarding_Tenant()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var application = await CreateApplicationAsync(formId, await GetSubmittedStatusIdAsync(), "REF-A", DateTime.UtcNow);
        var personId = await CreatePersonAsync("Jane Smith");
        _featureChecker!.IsEnabledAsync(SpecializationConsts.Onboarding).Returns(false);

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            SetAssignmentAsync([application.Id], personId, (personId, "Reviewer")));

        exception.Code.ShouldBe("GrantManager:OnboardingAssignmentNotAvailable");

        using var uow = _unitOfWorkManager.Begin();
        var record = await _provider.GetByIdAsync(application.Id);
        record.ShouldNotBeNull();
        record.OwnerId.ShouldBeNull();
        record.Assignees.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SetAssignmentAsync_Should_Reject_Duplicate_Assignee()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var application = await CreateApplicationAsync(formId, await GetSubmittedStatusIdAsync(), "REF-A", DateTime.UtcNow);
        var personId = await CreatePersonAsync("Jane Smith");

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            SetAssignmentAsync([application.Id], null, (personId, "One"), (personId, "Two")));

        exception.Code.ShouldBe("GrantManager:OnboardingDuplicateAssignee");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SetAssignmentAsync_Should_Reject_Unknown_Person()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var application = await CreateApplicationAsync(formId, await GetSubmittedStatusIdAsync(), "REF-A", DateTime.UtcNow);

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            SetAssignmentAsync([application.Id], Guid.NewGuid()));

        exception.Code.ShouldBe("GrantManager:OnboardingAssigneeNotFound");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetPagedListAsync_Should_Filter_And_Sort_By_Owner_And_Assignee()
    {
        var category = $"OnboardingTest-{Guid.NewGuid()}";
        var formId = await CreateFormAsync(category);
        var statusId = await GetSubmittedStatusIdAsync();
        var first = await CreateApplicationAsync(formId, statusId, "REF-A", DateTime.UtcNow);
        var second = await CreateApplicationAsync(formId, statusId, "REF-B", DateTime.UtcNow);
        await CreateApplicationAsync(formId, statusId, "REF-C", DateTime.UtcNow);
        var zaraId = await CreatePersonAsync("Zara Owner");
        var adamId = await CreatePersonAsync("Adam Owner");
        var janeId = await CreatePersonAsync("Jane Smith");

        await SetAssignmentAsync([first.Id], zaraId, (janeId, "Program Lead"));
        await SetAssignmentAsync([second.Id], adamId);

        using var uow = _unitOfWorkManager.Begin();

        var byOwner = await _provider.GetPagedListAsync(0, 10, null, category,
            staticColumnFilters: [new ColumnFilterDto { Name = "ownerName", Value = "ZARA" }]);
        byOwner.Items.Single().Id.ShouldBe(first.Id);

        var byRole = await _provider.GetPagedListAsync(0, 10, null, category,
            staticColumnFilters: [new ColumnFilterDto { Name = "assignees", Value = "program lead" }]);
        byRole.Items.Single().Id.ShouldBe(first.Id);

        var bySearch = await _provider.GetPagedListAsync(0, 10, null, category, filter: "adam");
        bySearch.Items.Single().Id.ShouldBe(second.Id);

        var sorted = await _provider.GetPagedListAsync(0, 10, "ownerName DESC", category);
        sorted.Items[0].Id.ShouldBe(first.Id);
        sorted.Items[1].Id.ShouldBe(second.Id);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetAssignableUsersAsync_Should_Include_Persons_Except_AI()
    {
        var personId = await CreatePersonAsync("Jane Smith");

        using var uow = _unitOfWorkManager.Begin();
        var users = await _provider.GetAssignableUsersAsync();

        users.ShouldContain(u => u.Id == personId && u.Name == "Jane Smith");
        users.ShouldNotContain(u => u.Id == Unity.GrantManager.Assessments.AIScoringConstants.AiPersonId);
    }
}
