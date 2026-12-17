using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;


namespace Unity.GrantManager.Applicants;

public class ApplicantListContactTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
{
    [Fact]
    public async Task List_UsesFirstActiveApplicantLinkForBothColumns()
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var applicants = GetRequiredService<IRepository<Applicant, Guid>>();
        var contacts = GetRequiredService<IRepository<Contact, Guid>>();
        var links = GetRequiredService<IRepository<ContactLink, Guid>>();
        var firstApplicant = await applicants.InsertAsync(new Applicant { ApplicantName = "First link test" }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var noContactApplicant = await applicants.InsertAsync(new Applicant { ApplicantName = "No link test" }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var primaryApplicant = await applicants.InsertAsync(new Applicant { ApplicantName = "Primary link test" }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);
        var contact = await contacts.InsertAsync(new Contact { Name = "Contact" }, autoSave: true, cancellationToken: TestContext.Current.CancellationToken);

        async Task AddLink(Guid applicantId, string entityType, string role, bool primary, bool active, int year)
        {
            await links.InsertAsync(new ContactLink
            {
                ContactId = contact.Id, RelatedEntityId = applicantId, RelatedEntityType = entityType,
                Role = role, IsPrimary = primary, IsActive = active,
                CreationTime = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            }, autoSave: true);
        }

        await AddLink(firstApplicant.Id, "Applicant", "Financial", true, false, 2020);
        await AddLink(firstApplicant.Id, "Other", "Executive", true, true, 2021);
        await AddLink(firstApplicant.Id, "Applicant", "Primary", false, true, 2022);
        await AddLink(firstApplicant.Id, "Applicant", "SigningAuthority", true, true, 2023);
        await AddLink(primaryApplicant.Id, "Applicant", "Financial", true, true, 2024);

        var records = await GetRequiredService<IApplicantRepository>().GetApplicantListRecordsAsync();
        var firstRecord = records.Single(item => item.Id == firstApplicant.Id);
        firstRecord.ContactType.ShouldBe("Primary");
        firstRecord.ContactIsPrimary.ShouldBe(false);
        var missing = records.Single(item => item.Id == noContactApplicant.Id);
        missing.ContactType.ShouldBeNull();
        missing.ContactIsPrimary.ShouldBeNull();

        var result = await GetRequiredService<IApplicantAppService>().GetListAsync(new ApplicantListRequestDto());
        var first = result.Items.Single(item => item.Id == firstApplicant.Id);
        first.ContactType.ShouldBe("Primary Contact");
        first.ContactIsPrimary.ShouldBe(false);
        var primary = result.Items.Single(item => item.Id == primaryApplicant.Id);
        primary.ContactType.ShouldBe("Financial Officer");
        primary.ContactIsPrimary.ShouldBe(true);
    }
}
