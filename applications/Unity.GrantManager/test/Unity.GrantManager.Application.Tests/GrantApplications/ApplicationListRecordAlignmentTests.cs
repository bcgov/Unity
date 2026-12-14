using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.GrantManager.GrantApplications;

/// <summary>
/// Verifies that <see cref="IApplicationRepository.GetApplicationListRecordsAsync"/> returns
/// field values consistent with the full-entity data returned by
/// <see cref="IApplicationRepository.WithFullDetailsAsync"/> for the same filter inputs.
/// </summary>
public class ApplicationListRecordAlignmentTests : GrantManagerApplicationTestBase
{
    private readonly IApplicationRepository _applicationRepository;
    private readonly IRepository<ApplicationContact, Guid> _applicationContactRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public ApplicationListRecordAlignmentTests(ITestOutputHelper outputHelper) : base(outputHelper)
    {
        _applicationRepository = GetRequiredService<IApplicationRepository>();
        _applicationContactRepository = GetRequiredService<IRepository<ApplicationContact, Guid>>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithNullRequestedFields_ReturnsSameCount_As_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        listRecords.Count.ShouldBe(fullDetails.Count);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_ReadsContactTwoFromApplicationContact()
    {
        using var uow = _unitOfWorkManager.Begin();
        var application = (await _applicationRepository.WithFullDetailsAsync(0, int.MaxValue)).First();
        var existing = await _applicationContactRepository.FirstOrDefaultAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.Contact2, cancellationToken: TestContext.Current.CancellationToken);
        if (existing != null)
        {
            await _applicationContactRepository.DeleteAsync(existing, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        }
        await _applicationContactRepository.InsertAsync(new ApplicationContact
        {
            ApplicationId = application.Id,
            ContactType = ApplicationContactOptionList.Contact2,
            ContactName = "Contact Two",
            ContactTitle = "Director",
            ContactEmail = "two@example.com",
            ContactWorkPhone = "555-0101",
            ContactMobilePhone = "555-0102"
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var records = await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contact2Name", "contact2Title", "contact2Email", "contact2BusinessPhone", "contact2CellPhone"]);
        var record = records.Single(item => item.Id == application.Id);
        record.Contact2Name.ShouldBe("Contact Two");
        record.Contact2Title.ShouldBe("Director");
        record.Contact2Email.ShouldBe("two@example.com");
        record.Contact2BusinessPhone.ShouldBe("555-0101");
        record.Contact2CellPhone.ShouldBe("555-0102");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ContactTypes_UseMatchingActiveApplicantLinks_AndDisplayRoleLabels()
    {
        using var uow = _unitOfWorkManager.Begin();
        var application = (await _applicationRepository.WithFullDetailsAsync(0, int.MaxValue)).First();
        var contactRepository = GetRequiredService<IRepository<Contact, Guid>>();
        var linkRepository = GetRequiredService<IRepository<ContactLink, Guid>>();
        var appService = GetRequiredService<IGrantApplicationAppService>();

        var existing = await _applicationContactRepository.GetListAsync(c => c.ApplicationId == application.Id, cancellationToken: TestContext.Current.CancellationToken);
        foreach (var item in existing.Where(c => c.ContactType == ApplicationContactOptionList.ContactInformation
                                                  || c.ContactType == ApplicationContactOptionList.Contact2))
        {
            await _applicationContactRepository.DeleteAsync(item, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        }

        async Task<Contact> AddContact(string name)
        {
            return await contactRepository.InsertAsync(new Contact
            {
                Name = name, Title = "Director", Email = name + "@example.test",
                WorkPhoneNumber = "123", MobilePhoneNumber = "456"
            }, autoSave: true);
        }

        async Task AddLink(Contact contact, string role, bool primary, bool active)
        {
            await linkRepository.InsertAsync(new ContactLink
            {
                ContactId = contact.Id, RelatedEntityType = "Applicant", RelatedEntityId = application.ApplicantId,
                Role = role, IsPrimary = primary, IsActive = active
            }, autoSave: true);
        }

        foreach (var (type, name) in new[]
        {
            (ApplicationContactOptionList.ContactInformation, "list-contact-one"),
            (ApplicationContactOptionList.Contact2, "list-contact-two")
        })
        {
            await _applicationContactRepository.InsertAsync(new ApplicationContact
            {
                ApplicationId = application.Id, ContactType = type, ContactName = name,
                ContactTitle = "Director", ContactEmail = name + "@example.test",
                ContactWorkPhone = "123", ContactMobilePhone = "456"
            }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        }

        var one = await AddContact("list-contact-one");
        var two = await AddContact("list-contact-two");
        await AddLink(one, "General", false, true);
        await AddLink(one, "Primary", true, true);
        await AddLink(two, "SigningAuthority", false, true);
        await AddLink(two, "Financial", true, false);
        await linkRepository.InsertAsync(new ContactLink
        {
            ContactId = two.Id, RelatedEntityType = "Other", RelatedEntityId = application.ApplicantId,
            Role = "Financial", IsPrimary = true, IsActive = true
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        await linkRepository.InsertAsync(new ContactLink
        {
            ContactId = two.Id, RelatedEntityType = "Applicant", RelatedEntityId = Guid.NewGuid(),
            Role = "Financial", IsPrimary = true, IsActive = true
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var records = await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contactType", "contact2Type"]);
        var record = records.Single(item => item.Id == application.Id);
        record.ContactType.ShouldBe("Primary");
        record.Contact2Type.ShouldBe("SigningAuthority");

        var result = await appService.GetListAsync(new GrantApplicationListInputDto
        {
            RequestedFields = ["contactType", "contact2Type"]
        });
        var dto = result.Items.Single(item => item.Id == application.Id);
        dto.ContactType.ShouldBe("Primary Contact");
        dto.Contact2Type.ShouldBe("Additional Signing Authority");

        var onlyOne = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contactType"])).Single(item => item.Id == application.Id);
        onlyOne.ContactType.ShouldBe("Primary");
        onlyOne.Contact2Type.ShouldBeNull();
        var onlyTwo = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["CONTACT2TYPE"])).Single(item => item.Id == application.Id);
        onlyTwo.ContactType.ShouldBeNull();
        onlyTwo.Contact2Type.ShouldBe("SigningAuthority");
        var neither = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["projectName"])).Single(item => item.Id == application.Id);
        neither.ContactType.ShouldBeNull();
        neither.Contact2Type.ShouldBeNull();

        var primaryOne = (await linkRepository.GetListAsync(l => l.ContactId == one.Id && l.IsPrimary, cancellationToken: TestContext.Current.CancellationToken)).Single();
        primaryOne.Role = "Custom legacy role";
        await linkRepository.UpdateAsync(primaryOne, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        result = await appService.GetListAsync(new GrantApplicationListInputDto
        {
            RequestedFields = ["contactType"]
        });
        result.Items.Single(item => item.Id == application.Id).ContactType.ShouldBe("Custom legacy role");

        var contact2Snapshot = (await _applicationContactRepository.GetListAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.Contact2, cancellationToken: TestContext.Current.CancellationToken)).Single();
        contact2Snapshot.ContactEmail = "different@example.test";
        await _applicationContactRepository.UpdateAsync(contact2Snapshot, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var withoutMatch = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contact2Type"])).Single(item => item.Id == application.Id);
        withoutMatch.Contact2Type.ShouldBeNull();
        contact2Snapshot.ContactEmail = "list-contact-two@example.test";
        await _applicationContactRepository.UpdateAsync(contact2Snapshot, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var activeTwo = (await linkRepository.GetListAsync(l => l.ContactId == two.Id && l.IsActive
            && l.RelatedEntityType == "Applicant" && l.RelatedEntityId == application.ApplicantId, cancellationToken: TestContext.Current.CancellationToken)).Single();
        activeTwo.IsActive = false;
        await linkRepository.UpdateAsync(activeTwo, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var withoutActiveLink = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contact2Type"])).Single(item => item.Id == application.Id);
        withoutActiveLink.Contact2Type.ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ContactType_UsesApplicantAgentWhenApplicationContactIsMissing()
    {
        using var uow = _unitOfWorkManager.Begin();
        var application = (await _applicationRepository.WithFullDetailsAsync(0, int.MaxValue)).First();
        var appContacts = await _applicationContactRepository.GetListAsync(c =>
            c.ApplicationId == application.Id && c.ContactType == ApplicationContactOptionList.ContactInformation, cancellationToken: TestContext.Current.CancellationToken);
        foreach (var item in appContacts)
        {
            await _applicationContactRepository.DeleteAsync(item, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        }

        var agentRepository = GetRequiredService<IRepository<ApplicantAgent, Guid>>();
        var agent = await agentRepository.FirstOrDefaultAsync(a => a.ApplicationId == application.Id, cancellationToken: TestContext.Current.CancellationToken);
        if (agent == null)
        {
            agent = await agentRepository.InsertAsync(new ApplicantAgent
            {
                ApplicationId = application.Id, ApplicantId = application.ApplicantId
            }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        }
        agent.Name = "fallback-contact";
        agent.Title = "Manager";
        agent.Email = "fallback@example.test";
        agent.Phone = "123";
        agent.Phone2 = "456";
        await agentRepository.UpdateAsync(agent, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var contact = await GetRequiredService<IRepository<Contact, Guid>>().InsertAsync(new Contact
        {
            Name = agent.Name, Title = agent.Title, Email = agent.Email,
            WorkPhoneNumber = agent.Phone, MobilePhoneNumber = agent.Phone2
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        await GetRequiredService<IRepository<ContactLink, Guid>>().InsertAsync(new ContactLink
        {
            ContactId = contact.Id, RelatedEntityType = "Applicant", RelatedEntityId = application.ApplicantId,
            Role = "Executive", IsActive = true
        }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        var record = (await _applicationRepository.GetApplicationListRecordsAsync(0, int.MaxValue,
            requestedFields: ["contactType"])).Single(item => item.Id == application.Id);
        record.ContactType.ShouldBe("Executive");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_ScalarFields_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        fullDetails.ShouldNotBeEmpty();

        foreach (var app in fullDetails)
        {
            var rec = listRecords.FirstOrDefault(r => r.Id == app.Id);
            rec.ShouldNotBeNull($"No ApplicationListRecord found for Application Id={app.Id}");

            rec.ProjectName.ShouldBe(app.ProjectName, $"ProjectName mismatch for Id={app.Id}");
            rec.ReferenceNo.ShouldBe(app.ReferenceNo, $"ReferenceNo mismatch for Id={app.Id}");
            rec.RequestedAmount.ShouldBe(app.RequestedAmount, $"RequestedAmount mismatch for Id={app.Id}");
            rec.TotalProjectBudget.ShouldBe(app.TotalProjectBudget, $"TotalProjectBudget mismatch for Id={app.Id}");
            rec.EconomicRegion.ShouldBe(app.EconomicRegion, $"EconomicRegion mismatch for Id={app.Id}");
            rec.City.ShouldBe(app.City, $"City mismatch for Id={app.Id}");
            rec.SubmissionDate.ShouldBe(app.SubmissionDate, $"SubmissionDate mismatch for Id={app.Id}");
            rec.OwnerId.ShouldBe(app.OwnerId, $"OwnerId mismatch for Id={app.Id}");
            rec.ApplicantId.ShouldBe(app.ApplicantId, $"ApplicantId mismatch for Id={app.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_StatusAndCategory_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        foreach (var app in fullDetails)
        {
            var rec = listRecords.First(r => r.Id == app.Id);

            rec.Status.ShouldBe(app.ApplicationStatus.InternalStatus,
                $"Status (InternalStatus) mismatch for Id={app.Id}");
            rec.Category.ShouldBe(app.ApplicationForm.Category ?? string.Empty,
                $"Category mismatch for Id={app.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_ApplicantFields_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        foreach (var app in fullDetails)
        {
            var rec = listRecords.First(r => r.Id == app.Id);
            var applicant = app.Applicant;

            rec.ApplicantName.ShouldBe(applicant.ApplicantName,
                $"ApplicantName mismatch for Id={app.Id}");
            rec.ApplicantOrgName.ShouldBe(applicant.OrgName,
                $"ApplicantOrgName mismatch for Id={app.Id}");
            rec.ApplicantOrgNumber.ShouldBe(applicant.OrgNumber,
                $"ApplicantOrgNumber mismatch for Id={app.Id}");
            rec.ApplicantOrgStatus.ShouldBe(applicant.OrgStatus,
                $"ApplicantOrgStatus mismatch for Id={app.Id}");
            rec.ApplicantSector.ShouldBe(applicant.Sector,
                $"ApplicantSector mismatch for Id={app.Id}");
            rec.ApplicantSubSector.ShouldBe(applicant.SubSector,
                $"ApplicantSubSector mismatch for Id={app.Id}");
            rec.ApplicantOrganizationType.ShouldBe(applicant.OrganizationType,
                $"ApplicantOrganizationType mismatch for Id={app.Id}");
            rec.ApplicantApproxNumberOfEmployees.ShouldBe(applicant.ApproxNumberOfEmployees,
                $"ApplicantApproxNumberOfEmployees mismatch for Id={app.Id}");
            rec.ApplicantIndigenousOrgInd.ShouldBe(applicant.IndigenousOrgInd,
                $"ApplicantIndigenousOrgInd mismatch for Id={app.Id}");
            rec.ApplicantRedStop.ShouldBe(applicant.RedStop,
                $"ApplicantRedStop mismatch for Id={app.Id}");
            rec.ApplicantUnityApplicantId.ShouldBe(applicant.UnityApplicantId,
                $"ApplicantUnityApplicantId mismatch for Id={app.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_CollectionCounts_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        foreach (var app in fullDetails)
        {
            var rec = listRecords.First(r => r.Id == app.Id);

            rec.Tags.Count.ShouldBe(
                app.ApplicationTags?.Count ?? 0,
                $"Tag count mismatch for Id={app.Id}");
            rec.Assignments.Count.ShouldBe(
                app.ApplicationAssignments?.Count ?? 0,
                $"Assignment count mismatch for Id={app.Id}");
            rec.Links.Count.ShouldBe(
                app.ApplicationLinks?.Count ?? 0,
                $"Link count mismatch for Id={app.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_ContactFields_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);
        var applicationContacts = await _applicationContactRepository.GetListAsync(c =>
            c.ContactType == ApplicationContactOptionList.ContactInformation, cancellationToken: TestContext.Current.CancellationToken);
        var contactsByApplication = applicationContacts
            .GroupBy(c => c.ApplicationId)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var app in fullDetails)
        {
            var rec = listRecords.First(r => r.Id == app.Id);
            contactsByApplication.TryGetValue(app.Id, out var contact);

            rec.ContactName.ShouldBe(contact?.ContactName ?? app.ApplicantAgent?.Name,
                $"ContactName mismatch for Id={app.Id}");
            rec.ContactTitle.ShouldBe(contact?.ContactTitle ?? app.ApplicantAgent?.Title,
                $"ContactTitle mismatch for Id={app.Id}");
            rec.ContactEmail.ShouldBe(contact?.ContactEmail ?? app.ApplicantAgent?.Email,
                $"ContactEmail mismatch for Id={app.Id}");
            rec.ContactBusinessPhone.ShouldBe(contact?.ContactWorkPhone ?? app.ApplicantAgent?.Phone,
                $"ContactBusinessPhone mismatch for Id={app.Id}");
            rec.ContactCellPhone.ShouldBe(contact?.ContactMobilePhone ?? app.ApplicantAgent?.Phone2,
                $"ContactCellPhone mismatch for Id={app.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_OwnerFields_Match_WithFullDetailsAsync()
    {
        using var uow = _unitOfWorkManager.Begin();

        var fullDetails = await _applicationRepository.WithFullDetailsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        foreach (var app in fullDetails)
        {
            var rec = listRecords.First(r => r.Id == app.Id);

            if (app.Owner != null)
            {
                rec.OwnerPersonId.ShouldBe(app.Owner.Id,
                    $"OwnerPersonId mismatch for Id={app.Id}");
                rec.OwnerFullName.ShouldBe(app.Owner.FullName,
                    $"OwnerFullName mismatch for Id={app.Id}");
            }
            else
            {
                rec.OwnerPersonId.ShouldBeNull($"Expected null OwnerPersonId for Id={app.Id}");
                rec.OwnerFullName.ShouldBeNull($"Expected null OwnerFullName for Id={app.Id}");
            }
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_KnownApplication1_HasExpectedFieldValues()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        var rec = listRecords.FirstOrDefault(r => r.Id == GrantManagerTestData.Application1_Id);
        rec.ShouldNotBeNull("Application1 seed data should be present in list records");

        rec.ProjectName.ShouldBe("Application For Integration Test Funding");
        rec.ReferenceNo.ShouldBe("TEST12345");
        rec.RequestedAmount.ShouldBe(3456.13m);
        rec.ApplicantId.ShouldBe(GrantManagerTestData.Applicant1_Id);
        rec.ApplicantName.ShouldBe("Integration Tester 1");
        rec.Status.ShouldBe("Submitted");
        rec.SubmissionDate.ShouldBe(new DateTime(2023, 1, 1, 12, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_KnownApplication2_HasExpectedFieldValues()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: null);

        var rec = listRecords.FirstOrDefault(r => r.Id == GrantManagerTestData.Application2_Id);
        rec.ShouldNotBeNull("Application2 seed data should be present in list records");

        rec.ProjectName.ShouldBe("Application 2 For Integration Test Funding");
        rec.ReferenceNo.ShouldBe("TEST67890");
        rec.RequestedAmount.ShouldBe(5000m);
        rec.ApplicantId.ShouldBe(GrantManagerTestData.Applicant1_Id);
        rec.ApplicantName.ShouldBe("Integration Tester 1");
        rec.Status.ShouldBe("Submitted");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithTagsRequestedField_ExcludesContactAndOwnerData()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: ["applicationTag"]);

        listRecords.ShouldNotBeEmpty();

        foreach (var rec in listRecords)
        {
            rec.ContactName.ShouldBeNull(
                $"ContactName should not be loaded when only 'applicationTag' is requested for Id={rec.Id}");
            rec.OwnerPersonId.ShouldBeNull(
                $"OwnerPersonId should not be loaded when only 'applicationTag' is requested for Id={rec.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithAssigneesRequestedField_ExcludesContactAndOwnerData()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: ["assignees"]);

        listRecords.ShouldNotBeEmpty();

        foreach (var rec in listRecords)
        {
            rec.ContactName.ShouldBeNull(
                $"ContactName should not be loaded when only 'assignees' is requested for Id={rec.Id}");
            rec.OwnerPersonId.ShouldBeNull(
                $"OwnerPersonId should not be loaded when only 'assignees' is requested for Id={rec.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithContactFieldRequested_ExcludesTagsAssignmentsLinks()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: ["contactEmail"]);

        listRecords.ShouldNotBeEmpty();

        foreach (var rec in listRecords)
        {
            rec.Tags.ShouldBeEmpty(
                $"Tags should not be loaded when only contact fields are requested for Id={rec.Id}");
            rec.Assignments.ShouldBeEmpty(
                $"Assignments should not be loaded when only contact fields are requested for Id={rec.Id}");
            rec.Links.ShouldBeEmpty(
                $"Links should not be loaded when only contact fields are requested for Id={rec.Id}");
            rec.OwnerPersonId.ShouldBeNull(
                $"OwnerPersonId should not be loaded when only contact fields are requested for Id={rec.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithOwnerRequestedField_ExcludesTagsAssignmentsLinks()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: ["Owner"]);

        listRecords.ShouldNotBeEmpty();

        foreach (var rec in listRecords)
        {
            rec.Tags.ShouldBeEmpty(
                $"Tags should not be loaded when only 'Owner' is requested for Id={rec.Id}");
            rec.Assignments.ShouldBeEmpty(
                $"Assignments should not be loaded when only 'Owner' is requested for Id={rec.Id}");
            rec.Links.ShouldBeEmpty(
                $"Links should not be loaded when only 'Owner' is requested for Id={rec.Id}");
            rec.ContactName.ShouldBeNull(
                $"ContactName should not be loaded when only 'Owner' is requested for Id={rec.Id}");
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetApplicationListRecordsAsync_WithEmptyRequestedFields_ExcludesAllOptionalData()
    {
        using var uow = _unitOfWorkManager.Begin();

        var listRecords = await _applicationRepository.GetApplicationListRecordsAsync(
            skipCount: 0,
            maxResultCount: int.MaxValue,
            requestedFields: []);

        listRecords.ShouldNotBeEmpty();

        foreach (var rec in listRecords)
        {
            rec.Tags.ShouldBeEmpty(
                $"Tags should not be loaded when requestedFields is empty for Id={rec.Id}");
            rec.Assignments.ShouldBeEmpty(
                $"Assignments should not be loaded when requestedFields is empty for Id={rec.Id}");
            rec.Links.ShouldBeEmpty(
                $"Links should not be loaded when requestedFields is empty for Id={rec.Id}");
            rec.ContactName.ShouldBeNull(
                $"ContactName should not be loaded when requestedFields is empty for Id={rec.Id}");
            rec.OwnerPersonId.ShouldBeNull(
                $"OwnerPersonId should not be loaded when requestedFields is empty for Id={rec.Id}");
        }
    }
}