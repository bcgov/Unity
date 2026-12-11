using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.TestHelpers;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Linq;
using Xunit;

namespace Unity.GrantManager.Applicants;

public class ApplicationContactPrimaryTests
{
    private readonly Guid _applicantId = Guid.NewGuid();
    private readonly Guid _applicationId = Guid.NewGuid();
    private readonly List<ApplicationContact> _applicationContacts = [];
    private readonly List<Contact> _contacts = [];
    private readonly List<ContactLink> _links = [];
    private readonly ApplicationApplicantAppService _service;

    public ApplicationContactPrimaryTests()
    {
        var asyncExecuter = Substitute.For<IAsyncQueryableExecuter>();
        asyncExecuter.FirstOrDefaultAsync(
                Arg.Any<IQueryable<ApplicationContact>>(),
                Arg.Any<Expression<Func<ApplicationContact, bool>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IQueryable<ApplicationContact>>()
                .FirstOrDefault(call.Arg<Expression<Func<ApplicationContact, bool>>>().Compile()));
        asyncExecuter.AnyAsync(
                Arg.Any<IQueryable<ContactLink>>(),
                Arg.Any<Expression<Func<ContactLink, bool>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IQueryable<ContactLink>>()
                .Any(call.Arg<Expression<Func<ContactLink, bool>>>().Compile()));
        asyncExecuter.FirstOrDefaultAsync(
                Arg.Any<IQueryable<ContactLink>>(),
                Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IQueryable<ContactLink>>().FirstOrDefault());
        asyncExecuter.ToListAsync(Arg.Any<IQueryable<ContactLink>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IQueryable<ContactLink>>().ToList());

        var applicationContactRepository = Substitute.For<IRepository<ApplicationContact, Guid>>();
        applicationContactRepository.AsyncExecuter.Returns(asyncExecuter);
        applicationContactRepository.GetQueryableAsync().Returns(_applicationContacts.AsAsyncQueryable());
        applicationContactRepository.InsertAsync(Arg.Any<ApplicationContact>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var contact = WithId(call.Arg<ApplicationContact>(), Guid.NewGuid());
                _applicationContacts.Add(contact);
                return contact;
            });
        applicationContactRepository.UpdateAsync(Arg.Any<ApplicationContact>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ApplicationContact>());

        var applicationRepository = Substitute.For<IApplicationRepository>();
        applicationRepository.GetAsync(_applicationId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(WithId(new Application { ApplicantId = _applicantId }, _applicationId));

        var contactRepository = Substitute.For<IContactRepository>();
        contactRepository.InsertAsync(Arg.Any<Contact>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var contact = WithId(call.Arg<Contact>(), Guid.NewGuid());
                _contacts.Add(contact);
                return contact;
            });
        contactRepository.GetQueryableAsync().Returns(_contacts.AsAsyncQueryable());
        contactRepository.GetAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => _contacts.Single(contact => contact.Id == call.Arg<Guid>()));
        contactRepository.UpdateAsync(Arg.Any<Contact>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Contact>());
        var linkRepository = Substitute.For<IContactLinkRepository>();
        linkRepository.AsyncExecuter.Returns(asyncExecuter);
        linkRepository.GetQueryableAsync().Returns(_links.AsAsyncQueryable());
        linkRepository.InsertAsync(Arg.Any<ContactLink>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var link = WithId(call.Arg<ContactLink>(), Guid.NewGuid());
                _links.Add(link);
                return link;
            });
        linkRepository.UpdateAsync(Arg.Any<ContactLink>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ContactLink>());

        var services = new ServiceCollection();
        services.AddSingleton(asyncExecuter);
        services.AddSingleton<IContactRepository>(contactRepository);
        services.AddSingleton<IContactLinkRepository>(linkRepository);
        var lazyServices = new AbpLazyServiceProvider(services.BuildServiceProvider());
        var manager = new ContactManager(contactRepository, linkRepository) { LazyServiceProvider = lazyServices };
        services.AddSingleton<IContactManager>(manager);
        _service = new ApplicationApplicantAppService(
            Substitute.For<IApplicantRepository>(),
            applicationRepository,
            applicationContactRepository,
            Substitute.For<IApplicantAddressRepository>(),
            Substitute.For<ILocalEventBus>())
        {
            LazyServiceProvider = new AbpLazyServiceProvider(services.BuildServiceProvider())
        };
    }

    [Theory]
    [InlineData("none", true)]
    [InlineData("nonPrimary", true)]
    [InlineData("inactivePrimary", true)]
    [InlineData("otherApplicant", true)]
    [InlineData("otherEntityType", true)]
    [InlineData("existingPrimary", false)]
    public async Task NewContactOne_CreatesPrimaryLinkOnlyWhenNoneExists(string existingLink, bool createsPrimary)
    {
        if (existingLink != "none")
        {
            _links.Add(new ContactLink
            {
                ContactId = Guid.NewGuid(),
                RelatedEntityType = existingLink == "otherEntityType" ? "Other" : "Applicant",
                RelatedEntityId = existingLink == "otherApplicant" ? Guid.NewGuid() : _applicantId,
                IsActive = existingLink != "inactivePrimary",
                IsPrimary = existingLink != "nonPrimary"
            });
        }
        var originalLink = _links.SingleOrDefault();

        var saved = await _service.CreateOrUpdateContactInfoAsync(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Contact One",
            Title = "Coordinator",
            Email = "one@example.com",
            Phone = "555-0101",
            Phone2 = "555-0102"
        });

        saved.ContactType.ShouldBe(ApplicationContactOptionList.ContactInformation);
        _contacts.Count.ShouldBe(createsPrimary ? 1 : 0);
        var primaryLinks = _links.Where(l =>
            l.RelatedEntityType == "Applicant" && l.RelatedEntityId == _applicantId && l.IsActive && l.IsPrimary).ToList();
        primaryLinks.Count.ShouldBe(1);
        if (createsPrimary)
        {
            primaryLinks.Single().Role.ShouldBe("General");
            var contact = _contacts.Single();
            primaryLinks.Single().ContactId.ShouldBe(contact.Id);
            contact.Name.ShouldBe(saved.ContactName);
            contact.Title.ShouldBe(saved.ContactTitle);
            contact.Email.ShouldBe(saved.ContactEmail);
            contact.WorkPhoneNumber.ShouldBe(saved.ContactWorkPhone);
            contact.MobilePhoneNumber.ShouldBe(saved.ContactMobilePhone);
        }
        else
        {
            primaryLinks.Single().ShouldBeSameAs(originalLink);
        }
    }

    [Fact]
    public async Task NewContactOne_StoresSelectedRoleOnContactLink()
    {
        await _service.CreateOrUpdateContactInfoAsync(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Contact One",
            Role = "General"
        });

        _links.Single().Role.ShouldBe("General");
    }

    [Fact]
    public async Task ExistingContactOne_PartialSaveDoesNotCreatePrimaryOrClearOtherFields()
    {
        _applicationContacts.Add(WithId(new ApplicationContact
        {
            ApplicationId = _applicationId,
            ContactType = ApplicationContactOptionList.ContactInformation,
            ContactName = "Existing Contact",
            ContactEmail = "existing@example.com",
            ContactWorkPhone = "555-0101",
            ContactMobilePhone = "555-0102"
        }, Guid.NewGuid()));

        var saved = await _service.CreateOrUpdateContactInfoAsync(
            _applicationId, _applicantId, new ContactInfoDto { Title = "Director" }, ["ContactInfo.Title"]);

        saved.ContactTitle.ShouldBe("Director");
        saved.ContactName.ShouldBe("Existing Contact");
        saved.ContactEmail.ShouldBe("existing@example.com");
        saved.ContactWorkPhone.ShouldBe("555-0101");
        saved.ContactMobilePhone.ShouldBe("555-0102");
        _links.ShouldBeEmpty();
        _contacts.ShouldBeEmpty();
    }

    [Fact]
    public async Task NewContactTwo_SavesSharedFieldsAndRoleOnContactLink()
    {
        var saved = await _service.CreateOrUpdateContact2Async(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Contact Two",
            Title = "Director",
            Email = "two@example.com",
            Phone = "555-0201",
            Phone2 = "555-0202",
            Role = "Executive"
        });

        saved.ContactType.ShouldBe(ApplicationContactOptionList.Contact2);
        saved.ContactName.ShouldBe("Contact Two");
        saved.ContactTitle.ShouldBe("Director");
        saved.ContactEmail.ShouldBe("two@example.com");
        saved.ContactWorkPhone.ShouldBe("555-0201");
        saved.ContactMobilePhone.ShouldBe("555-0202");
        var link = _links.Single();
        link.Role.ShouldBe("Executive");
        link.IsPrimary.ShouldBeFalse();
        _contacts.Single().Id.ShouldBe(link.ContactId);
    }

    [Fact]
    public async Task ExistingContactTwo_PartialSaveClearsOnlyModifiedField()
    {
        _applicationContacts.Add(WithId(new ApplicationContact
        {
            ApplicationId = _applicationId,
            ContactType = ApplicationContactOptionList.Contact2,
            ContactName = "Existing Contact",
            ContactEmail = "existing@example.com",
            ContactWorkPhone = "555-0201",
            ContactMobilePhone = "555-0202"
        }, Guid.NewGuid()));

        var saved = await _service.CreateOrUpdateContact2Async(
            _applicationId, _applicantId, new ContactInfoDto(), ["Contact2.Email"]);

        saved.ContactEmail.ShouldBeNull();
        saved.ContactName.ShouldBe("Existing Contact");
        saved.ContactWorkPhone.ShouldBe("555-0201");
        saved.ContactMobilePhone.ShouldBe("555-0202");
        _links.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExistingContactTwo_UpdatesRoleOnExistingLinkWhenNameChanges()
    {
        await _service.CreateOrUpdateContact2Async(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Contact Two",
            Email = "two@example.com",
            Role = "General"
        });

        await _service.CreateOrUpdateContact2Async(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Updated Contact",
            Role = "Executive"
        }, ["Contact2.Name", "Contact2.Role"]);

        _applicationContacts.Single().ContactName.ShouldBe("Updated Contact");
        _contacts.Single().Name.ShouldBe("Updated Contact");
        _contacts.Single().Email.ShouldBe("two@example.com");
        _links.Single().Role.ShouldBe("Executive");
    }

    [Fact]
    public async Task ExistingContactTwo_UpdatesLinkedDetailsWithoutChangingRole()
    {
        await _service.CreateOrUpdateContact2Async(_applicationId, _applicantId, new ContactInfoDto
        {
            Name = "Contact Two",
            Email = "two@example.com",
            Role = "Executive"
        });
        _contacts.Single().HomePhoneNumber = "555-0300";
        _contacts.Single().WorkPhoneExtension = "123";

        await _service.CreateOrUpdateContact2Async(
            _applicationId, _applicantId, new ContactInfoDto { Email = "updated@example.com" },
            ["Contact2.Email"]);

        _applicationContacts.Single().ContactEmail.ShouldBe("updated@example.com");
        _contacts.Single().Email.ShouldBe("updated@example.com");
        _contacts.Single().HomePhoneNumber.ShouldBe("555-0300");
        _contacts.Single().WorkPhoneExtension.ShouldBe("123");
        _links.Single().Role.ShouldBe("Executive");
    }

    private static T WithId<T>(T entity, Guid id) where T : Entity<Guid>
    {
        EntityHelper.TrySetId(entity, () => id);
        return entity;
    }
}
