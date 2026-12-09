using NSubstitute;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.ApplicantProfile;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.TestHelpers;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Unity.GrantManager.ApplicantProfile
{
    public class ApplicantContactQueryServiceApplicantTests
    {
        private readonly IContactRepository _contactRepository;
        private readonly IContactLinkRepository _contactLinkRepository;
        private readonly IRepository<ApplicationFormSubmission, Guid> _submissionRepository;
        private readonly IRepository<ApplicationContact, Guid> _applicationContactRepository;
        private readonly IRepository<Application, Guid> _applicationRepository;
        private readonly ApplicantContactQueryService _service;

        public ApplicantContactQueryServiceApplicantTests()
        {
            _contactRepository = Substitute.For<IContactRepository>();
            _contactLinkRepository = Substitute.For<IContactLinkRepository>();
            _submissionRepository = Substitute.For<IRepository<ApplicationFormSubmission, Guid>>();
            _applicationContactRepository = Substitute.For<IRepository<ApplicationContact, Guid>>();
            _applicationRepository = Substitute.For<IRepository<Application, Guid>>();

            _service = new ApplicantContactQueryService(
                _contactRepository,
                _contactLinkRepository,
                _submissionRepository,
                _applicationContactRepository,
                _applicationRepository);
        }

        private static T WithId<T>(T entity, Guid id) where T : Entity<Guid>
        {
            EntityHelper.TrySetId(entity, () => id);
            return entity;
        }

        private void SetupEmptyRepositories()
        {
            _contactRepository.GetQueryableAsync().Returns(Array.Empty<Contact>().AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(Array.Empty<ContactLink>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(Array.Empty<Application>().AsAsyncQueryable());
        }

        [Fact]
        public async Task GetByApplicantIdAsync_WithEmptyGuid_ShouldReturnEmptyDto()
        {
            // Arrange
            SetupEmptyRepositories();

            // Act
            var result = await _service.GetByApplicantIdAsync(Guid.Empty);

            // Assert
            result.ShouldNotBeNull();
            result.Contacts.ShouldBeEmpty();
        }

        [Fact]
        public async Task GetByApplicantIdAsync_WithNoData_ShouldReturnEmptyDto()
        {
            // Arrange
            SetupEmptyRepositories();

            // Act
            var result = await _service.GetByApplicantIdAsync(Guid.NewGuid());

            // Assert
            result.Contacts.ShouldBeEmpty();
        }

        [Fact]
        public async Task GetByApplicantIdAsync_ShouldIncludeBothNumberedContactsWithoutApplicantAgents()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var applicationId = Guid.NewGuid();
            var contactId = Guid.NewGuid();

            var contact = WithId(new Contact { Name = "Applicant Linked", CreationTime = new DateTime(2024, 1, 1) }, contactId);
            var link = new ContactLink
            {
                ContactId = contactId,
                RelatedEntityType = "Applicant",
                RelatedEntityId = applicantId,
                IsActive = true,
                IsPrimary = false,
                Role = "General"
            };
            var application = WithId(new Application { ApplicantId = applicantId, ReferenceNo = "APP-001" }, applicationId);
            var appContact = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = ApplicationContactOptionList.AdditionalContact,
                ContactName = "App Contact",
                CreationTime = new DateTime(2024, 2, 1)
            }, Guid.NewGuid());
            var contactInfo = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = ApplicationContactOptionList.ContactInformation,
                ContactName = "Agent",
                CreationTime = new DateTime(2024, 3, 1)
            }, Guid.NewGuid());
            var contact2 = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = ApplicationContactOptionList.Contact2,
                ContactName = "Contact 2"
            }, Guid.NewGuid());

            _contactRepository.GetQueryableAsync().Returns(new[] { contact }.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(new[] { link }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(new[] { appContact, contactInfo, contact2 }.AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(new[] { application }.AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.Count.ShouldBe(4);
            result.Contacts.ShouldContain(c => c.ContactType == "Applicant" && c.IsEditable);
            result.Contacts.ShouldContain(c => c.ContactType == "Application" && !c.IsEditable && c.ReferenceNo == "APP-001");
            result.Contacts.ShouldNotContain(c => c.ContactType == "ApplicantAgent");
            result.Contacts.ShouldContain(c => c.Name == "Agent" && c.Role == "Contact #1");
            result.Contacts.ShouldContain(c => c.Name == "Contact 2" && c.Role == "Contact #2");
        }

        [Theory]
        [InlineData("Executive")]
        [InlineData("SigningAuthority")]
        [InlineData("Primary")]
        public async Task GetByApplicantIdAsync_ShouldUseLinkedRoleForContactTwo(string role)
        {
            var applicantId = Guid.NewGuid();
            var applicationId = Guid.NewGuid();
            var contactId = Guid.NewGuid();
            var linkedContact = WithId(new Contact
            {
                Name = "Signing Contact",
                Title = "Director",
                Email = "signing@example.com",
                MobilePhoneNumber = "555-0101",
                WorkPhoneNumber = "555-0102"
            }, contactId);
            var link = new ContactLink
            {
                ContactId = contactId,
                RelatedEntityType = "Applicant",
                RelatedEntityId = applicantId,
                Role = role,
                IsActive = true
            };
            var application = WithId(new Application { ApplicantId = applicantId, ReferenceNo = "APP-002" }, applicationId);
            var contact2 = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = ApplicationContactOptionList.Contact2,
                ContactName = linkedContact.Name,
                ContactTitle = linkedContact.Title,
                ContactEmail = linkedContact.Email,
                ContactMobilePhone = linkedContact.MobilePhoneNumber,
                ContactWorkPhone = linkedContact.WorkPhoneNumber,
                ContactWorkPhoneExtension = "123"
            }, Guid.NewGuid());

            _contactRepository.GetQueryableAsync().Returns(new[] { linkedContact }.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(new[] { link }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(new[] { contact2 }.AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(new[] { application }.AsAsyncQueryable());

            var result = await _service.GetByApplicantIdAsync(applicantId);

            result.Contacts.Count.ShouldBe(1);
            result.Contacts.Single().ContactId.ShouldBe(contactId);
            result.Contacts.Single().Role.ShouldBe(role);
            result.Contacts.Single().WorkPhoneExtension.ShouldBe("123");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetByApplicantIdAsync_ShouldSuppressOnlyTheMatchingLinkedContactInformation(bool matches)
        {
            var applicantId = Guid.NewGuid();
            var applicationId = Guid.NewGuid();
            var contactId = Guid.NewGuid();
            var linkedContact = WithId(new Contact
            {
                Name = "Contact One",
                Title = "Coordinator",
                Email = "contact@example.com",
                MobilePhoneNumber = "555-0101",
                WorkPhoneNumber = "555-0102"
            }, contactId);
            var link = new ContactLink
            {
                ContactId = contactId,
                RelatedEntityType = "Applicant",
                RelatedEntityId = applicantId,
                IsActive = true,
                IsPrimary = true
            };
            var application = WithId(new Application { ApplicantId = applicantId, ReferenceNo = "APP-001" }, applicationId);
            var numberedContacts = new[]
            {
                ApplicationContactOptionList.ContactInformation,
                ApplicationContactOptionList.Contact2
            }.Select(type => WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = type,
                ContactName = linkedContact.Name,
                ContactTitle = matches ? linkedContact.Title : "Director",
                ContactEmail = linkedContact.Email,
                ContactMobilePhone = linkedContact.MobilePhoneNumber,
                ContactWorkPhone = linkedContact.WorkPhoneNumber
            }, Guid.NewGuid())).ToArray();

            _contactRepository.GetQueryableAsync().Returns(new[] { linkedContact }.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(new[] { link }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(numberedContacts.AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(new[] { application }.AsAsyncQueryable());

            var result = await _service.GetByApplicantIdAsync(applicantId);

            result.Contacts.Count.ShouldBe(matches ? 2 : 3);
            var primary = result.Contacts.Single(c => c.IsPrimary);
            primary.ContactId.ShouldBe(contactId);
            primary.IsPrimaryInferred.ShouldBeFalse();
            result.Contacts.ShouldContain(c => c.Role == "Contact #2" && c.ReferenceNo == "APP-001");
            result.Contacts.Count(c => c.Role == "Contact #1").ShouldBe(1);
        }

        [Fact]
        public async Task GetByApplicantIdAsync_ShouldExcludeInactiveLinks()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var contactId = Guid.NewGuid();

            var contact = WithId(new Contact { Name = "Inactive" }, contactId);
            var link = new ContactLink
            {
                ContactId = contactId,
                RelatedEntityType = "Applicant",
                RelatedEntityId = applicantId,
                IsActive = false
            };

            _contactRepository.GetQueryableAsync().Returns(new[] { contact }.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(new[] { link }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(Array.Empty<Application>().AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.ShouldBeEmpty();
        }

        [Fact]
        public async Task GetByApplicantIdAsync_ShouldExcludeOtherApplicants()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var otherApplicantId = Guid.NewGuid();
            var contactId = Guid.NewGuid();

            var contact = WithId(new Contact { Name = "Other" }, contactId);
            var link = new ContactLink
            {
                ContactId = contactId,
                RelatedEntityType = "Applicant",
                RelatedEntityId = otherApplicantId,
                IsActive = true
            };

            _contactRepository.GetQueryableAsync().Returns(new[] { contact }.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(new[] { link }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(Array.Empty<Application>().AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.ShouldBeEmpty();
        }

        [Fact]
        public async Task GetByApplicantIdAsync_NoExplicitPrimary_ShouldMarkLatestAsPrimary()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var oldContactId = Guid.NewGuid();
            var newContactId = Guid.NewGuid();

            var contacts = new[]
            {
                WithId(new Contact { Name = "Older", CreationTime = new DateTime(2024, 1, 1) }, oldContactId),
                WithId(new Contact { Name = "Newest", CreationTime = new DateTime(2024, 6, 15) }, newContactId)
            };
            var links = new[]
            {
                new ContactLink { ContactId = oldContactId, RelatedEntityType = "Applicant", RelatedEntityId = applicantId, IsActive = true, IsPrimary = false },
                new ContactLink { ContactId = newContactId, RelatedEntityType = "Applicant", RelatedEntityId = applicantId, IsActive = true, IsPrimary = false }
            };

            _contactRepository.GetQueryableAsync().Returns(contacts.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(links.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(Array.Empty<Application>().AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.Count(c => c.IsPrimary).ShouldBe(1);
            result.Contacts.First(c => c.IsPrimary).Name.ShouldBe("Newest");
        }

        [Fact]
        public async Task GetByApplicantIdAsync_ExplicitPrimary_ShouldNotChangePrimary()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var oldContactId = Guid.NewGuid();
            var newContactId = Guid.NewGuid();

            var contacts = new[]
            {
                WithId(new Contact { Name = "Older Primary", CreationTime = new DateTime(2024, 1, 1) }, oldContactId),
                WithId(new Contact { Name = "Newer Not Primary", CreationTime = new DateTime(2024, 6, 15) }, newContactId)
            };
            var links = new[]
            {
                new ContactLink { ContactId = oldContactId, RelatedEntityType = "Applicant", RelatedEntityId = applicantId, IsActive = true, IsPrimary = true },
                new ContactLink { ContactId = newContactId, RelatedEntityType = "Applicant", RelatedEntityId = applicantId, IsActive = true, IsPrimary = false }
            };

            _contactRepository.GetQueryableAsync().Returns(contacts.AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(links.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(Array.Empty<ApplicationContact>().AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(Array.Empty<Application>().AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.Count(c => c.IsPrimary).ShouldBe(1);
            result.Contacts.First(c => c.IsPrimary).Name.ShouldBe("Older Primary");
        }

        [Fact]
        public async Task GetByApplicantIdAsync_ApplicationContacts_ShouldBeReadOnly()
        {
            // Arrange
            var applicantId = Guid.NewGuid();
            var applicationId = Guid.NewGuid();

            var application = WithId(new Application { ApplicantId = applicantId, ReferenceNo = "APP-XYZ" }, applicationId);
            var appContact = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = "Financial",
                ContactName = "Finance Person"
            }, Guid.NewGuid());
            var contactInfo = WithId(new ApplicationContact
            {
                ApplicationId = applicationId,
                ContactType = ApplicationContactOptionList.ContactInformation,
                ContactName = "Agent Person"
            }, Guid.NewGuid());

            _contactRepository.GetQueryableAsync().Returns(Array.Empty<Contact>().AsAsyncQueryable());
            _contactLinkRepository.GetQueryableAsync().Returns(Array.Empty<ContactLink>().AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(new[] { appContact }.AsAsyncQueryable());
            _applicationContactRepository.GetQueryableAsync().Returns(new[] { appContact, contactInfo }.AsAsyncQueryable());
            _applicationRepository.GetQueryableAsync().Returns(new[] { application }.AsAsyncQueryable());

            // Act
            var result = await _service.GetByApplicantIdAsync(applicantId);

            // Assert
            result.Contacts.Count.ShouldBe(2);
            result.Contacts.All(c => !c.IsEditable).ShouldBeTrue();
            result.Contacts.All(c => c.ReferenceNo == "APP-XYZ").ShouldBeTrue();
        }
    }
}
