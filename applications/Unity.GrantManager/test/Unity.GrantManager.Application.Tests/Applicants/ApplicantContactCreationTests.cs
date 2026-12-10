using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Volo.Abp.DependencyInjection;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Integrations.Orgbook;
using Unity.GrantManager.Intakes;
using Unity.GrantManager.TestHelpers;
using Unity.Payments.Integrations.Cas;
using Unity.Payments.Suppliers;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Unity.GrantManager.Applicants;

public class ApplicantContactCreationTests
{
    [Fact]
    public async Task CreateApplicantAgentAsync_StoresApplicationContactsByType()
    {
        var applicant = WithId(new Applicant(), Guid.NewGuid());
        var application = WithId(new Application { ApplicantId = applicant.Id }, Guid.NewGuid());
        var contactRows = new List<ApplicationContact>();
        var contactRepository = Substitute.For<IRepository<ApplicationContact, Guid>>();
        contactRepository.GetQueryableAsync().Returns(contactRows.AsAsyncQueryable());
        contactRepository.InsertAsync(
                Arg.Any<ApplicationContact>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var contact = WithId(call.Arg<ApplicationContact>(), Guid.NewGuid());
                contactRows.Add(contact);
                return contact;
            });

        var applicantAgentRepository = Substitute.For<IApplicantAgentRepository>();
        applicantAgentRepository.InsertAsync(
                Arg.Any<ApplicantAgent>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ApplicantAgent>());

        var contactManager = Substitute.For<IContactManager>();
        var contactLinkRepository = Substitute.For<IContactLinkRepository>();
        contactLinkRepository.GetQueryableAsync().Returns(new List<ContactLink>().AsAsyncQueryable());
        var services = new ServiceCollection();
        services.AddSingleton(contactManager);
        services.AddSingleton(contactLinkRepository);

        var service = new ApplicantAppService(
            Substitute.For<IApplicantRepository>(),
            Substitute.For<ISupplierService>(),
            Substitute.For<ISiteAppService>(),
            Substitute.For<IApplicantAddressRepository>(),
            Substitute.For<IOrgBookService>(),
            applicantAgentRepository,
            contactRepository,
            Substitute.For<IApplicationRepository>(),
            Substitute.For<IApplicantAddressManager>())
        {
            LazyServiceProvider = new AbpLazyServiceProvider(services.BuildServiceProvider())
        };

        await service.CreateApplicantAgentAsync(new ApplicantAgentDto
        {
            Applicant = applicant,
            Application = application,
            IntakeMap = new IntakeMapping
            {
                ContactName = "Applicant Contact",
                ContactTitle = "Coordinator",
                ContactEmail = "contact@example.com",
                ContactPhone = "555-0101",
                ContactPhone2 = "555-0102",
                Contact2Name = "Signing Authority",
                Contact2Title = "Director",
                Contact2Email = "signer@example.com",
                Contact2Phone = "555-0201",
                Contact2Phone2 = "555-0202"
            }
        });

        contactRows.Count.ShouldBe(2);
        var contactInfo = contactRows.Single(c => c.ContactType == ApplicationContactOptionList.ContactInformation);
        contactInfo.ApplicationId.ShouldBe(application.Id);
        contactInfo.ContactName.ShouldBe("Applicant Contact");
        contactInfo.ContactTitle.ShouldBe("Coordinator");
        contactInfo.ContactEmail.ShouldBe("contact@example.com");
        contactInfo.ContactWorkPhone.ShouldBe("555-0101");
        contactInfo.ContactMobilePhone.ShouldBe("555-0102");

        var contact2 = contactRows.Single(c => c.ContactType == ApplicationContactOptionList.Contact2);
        contact2.ApplicationId.ShouldBe(application.Id);
        contact2.ContactName.ShouldBe("Signing Authority");
        contact2.ContactTitle.ShouldBe("Director");
        contact2.ContactEmail.ShouldBe("signer@example.com");
        contact2.ContactWorkPhone.ShouldBe("555-0201");
        contact2.ContactMobilePhone.ShouldBe("555-0202");

        await contactManager.Received(1).CreatePrimaryIfMissingAsync(
            "Applicant",
            applicant.Id,
            Arg.Is<ContactInput>(i => i.Name == "Applicant Contact" && i.Email == "contact@example.com"),
            "General");
    }

    [Fact]
    public async Task CreateApplicantAgentAsync_SkipsContactsWithNoFields()
    {
        var applicant = WithId(new Applicant(), Guid.NewGuid());
        var application = WithId(new Application { ApplicantId = applicant.Id }, Guid.NewGuid());
        var contactRows = new List<ApplicationContact>();
        var contactRepository = Substitute.For<IRepository<ApplicationContact, Guid>>();
        contactRepository.GetQueryableAsync().Returns(contactRows.AsAsyncQueryable());
        contactRepository.InsertAsync(
                Arg.Any<ApplicationContact>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var contact = WithId(call.Arg<ApplicationContact>(), Guid.NewGuid());
                contactRows.Add(contact);
                return contact;
            });
        var applicantAgentRepository = Substitute.For<IApplicantAgentRepository>();
        applicantAgentRepository.InsertAsync(
                Arg.Any<ApplicantAgent>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ApplicantAgent>());
        var contactManager = Substitute.For<IContactManager>();
        var emptyLinkRepository = Substitute.For<IContactLinkRepository>();
        emptyLinkRepository.GetQueryableAsync().Returns(new List<ContactLink>().AsAsyncQueryable());
        var services = new ServiceCollection();
        services.AddSingleton(contactManager);
        services.AddSingleton(emptyLinkRepository);

        var service = new ApplicantAppService(
            Substitute.For<IApplicantRepository>(),
            Substitute.For<ISupplierService>(),
            Substitute.For<ISiteAppService>(),
            Substitute.For<IApplicantAddressRepository>(),
            Substitute.For<IOrgBookService>(),
            applicantAgentRepository,
            contactRepository,
            Substitute.For<IApplicationRepository>(),
            Substitute.For<IApplicantAddressManager>())
        {
            LazyServiceProvider = new AbpLazyServiceProvider(services.BuildServiceProvider())
        };

        await service.CreateApplicantAgentAsync(new ApplicantAgentDto
        {
            Applicant = applicant,
            Application = application,
            IntakeMap = new IntakeMapping
            {
                ContactName = "Applicant Contact",
                ContactEmail = "contact@example.com"
            }
        });

        contactRows.Single().ContactType.ShouldBe(ApplicationContactOptionList.ContactInformation);
    }

    [Fact]
    public async Task CreateApplicantAgentAsync_PreservesSubmissionIdentityWithoutContactFields()
    {
        var applicant = WithId(new Applicant(), Guid.NewGuid());
        var application = WithId(new Application { ApplicantId = applicant.Id }, Guid.NewGuid());
        var bceidUserGuid = Guid.NewGuid();
        var bceidBusinessGuid = Guid.NewGuid();
        var applicantAgentRepository = Substitute.For<IApplicantAgentRepository>();
        applicantAgentRepository.InsertAsync(
                Arg.Any<ApplicantAgent>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ApplicantAgent>());
        var contactRepository = Substitute.For<IRepository<ApplicationContact, Guid>>();
        contactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
        var applicationRepository = Substitute.For<IApplicationRepository>();
        applicationRepository.GetQueryableAsync().Returns(new[] { application }.AsAsyncQueryable());

        var service = new ApplicantAppService(
            Substitute.For<IApplicantRepository>(),
            Substitute.For<ISupplierService>(),
            Substitute.For<ISiteAppService>(),
            Substitute.For<IApplicantAddressRepository>(),
            Substitute.For<IOrgBookService>(),
            applicantAgentRepository,
            contactRepository,
            applicationRepository,
            Substitute.For<IApplicantAddressManager>());

        var result = await service.CreateApplicantAgentAsync(new ApplicantAgentDto
        {
            Applicant = applicant,
            Application = application,
            IntakeMap = new IntakeMapping
            {
                ApplicantAgent = new JObject
                {
                    ["oidc_sub_user"] = "submission-subject",
                    ["identity_provider"] = "bceidbusiness",
                    ["bceid_user_guid"] = bceidUserGuid.ToString(),
                    ["bceid_business_guid"] = bceidBusinessGuid.ToString(),
                    ["bceid_username"] = "submission-user",
                    ["bceid_business_name"] = "Submitting Organization",
                    ["name"] = "Submitting User",
                    ["email"] = "submitter@example.com"
                }
            }
        });

        await applicantAgentRepository.Received(1).InsertAsync(
            Arg.Is<ApplicantAgent>(agent =>
                agent == result
                && agent.ApplicantId == applicant.Id
                && agent.ApplicationId == application.Id
                && agent.OidcSubUser == "submission-subject"
                && agent.IdentityProvider == "bceidbusiness"
                && agent.BceidUserGuid == bceidUserGuid
                && agent.BceidBusinessGuid == bceidBusinessGuid
                && agent.BceidUserName == "submission-user"
                && agent.BceidBusinessName == "Submitting Organization"
                && agent.IdentityName == "Submitting User"
                && agent.IdentityEmail == "submitter@example.com"),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
        await contactRepository.DidNotReceive().InsertAsync(
            Arg.Any<ApplicationContact>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    private static T WithId<T>(T entity, Guid id) where T : Entity<Guid>
    {
        EntityHelper.TrySetId(entity, () => id);
        return entity;
    }
}
