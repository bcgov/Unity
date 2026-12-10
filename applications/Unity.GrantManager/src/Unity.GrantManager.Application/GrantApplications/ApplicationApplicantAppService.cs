using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Flex.WorksheetInstances;
using Unity.Flex.Worksheets;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Contacts;
using Unity.GrantManager.Flex;
using Unity.Modules.Shared;
using Unity.Modules.Shared.Correlation;
using Unity.Modules.Shared.Utils;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;

namespace Unity.GrantManager.GrantApplications;

[Authorize]
public class ApplicationApplicantAppService(
    IApplicantRepository applicantRepository,
    IApplicationRepository applicationRepository,
    IRepository<ApplicationContact, Guid> applicationContactRepository,
    IApplicantAddressRepository applicantAddressRepository,
    ILocalEventBus localEventBus) : GrantManagerAppService, IApplicationApplicantAppService
{
    private const string ApplicantEntityType = "Applicant";

    [Authorize(UnitySelector.Applicant.Default)]
    public async Task<ApplicantInfoDto> GetApplicantInfoTabAsync(Guid applicationId)
    {
        var application = await applicationRepository.WithBasicDetailsAsync(applicationId);
        if (application == null || !await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Default))
        {
            return new ApplicantInfoDto();
        }

        var applicantInfoDto = ObjectMapper.Map<Application, ApplicantInfoDto>(application);

        applicantInfoDto.ApplicationId = application.Id;
        applicantInfoDto.ApplicantId = application.ApplicantId;
        applicantInfoDto.ApplicationFormId = application.ApplicationFormId;
        applicantInfoDto.ApplicationReferenceNo = application.ReferenceNo;
        applicantInfoDto.ApplicantName = application.Applicant?.ApplicantName ?? string.Empty;
        applicantInfoDto.ApplicationStatusCode = application.ApplicationStatus.StatusCode;
        applicantInfoDto.ElectoralDistrict = application.ApplicantElectoralDistrict;

        //-- APPLICANT INFO SUMMARY
        if (application.Applicant != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Summary.Default))
        {
            applicantInfoDto.ApplicantSummary = ObjectMapper.Map<Applications.Applicant, ApplicantSummaryDto>(application.Applicant);
            applicantInfoDto.ApplicantSummary.FiscalDay = application.Applicant?.FiscalDay.ToString() ?? string.Empty;
        }
        else
        {
            applicantInfoDto.ApplicantSummary = new ApplicantSummaryDto();
        }

        //-- APPLICANT INFO CONTACT
        if (await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Contact.Default))
        {
            var contactInfo = await FindApplicationContactAsync(applicationId, ApplicationContactOptionList.ContactInformation);
            var contactInfoDto = contactInfo == null
                ? application?.ApplicantAgent != null
                    ? ObjectMapper.Map<ApplicantAgent, ContactInfoDto>(application.ApplicantAgent)
                    : new ContactInfoDto()
                : new ContactInfoDto
                {
                    ApplicantAgentId = contactInfo.Id,
                    ApplicationId = contactInfo.ApplicationId,
                    Name = contactInfo.ContactName,
                    Title = contactInfo.ContactTitle,
                    Email = contactInfo.ContactEmail,
                    Phone = contactInfo.ContactWorkPhone,
                    Phone2 = contactInfo.ContactMobilePhone
                };
            applicantInfoDto.ContactInfo = contactInfoDto;
            contactInfoDto.Role = application is null
                ? null
                : await GetApplicantContactRoleAsync(application.ApplicantId, contactInfoDto);
        }
        else
        {
            applicantInfoDto.ContactInfo = new ContactInfoDto();
        }

        //-- SIGNING AUTHORITY
        if (application != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Authority.Default))
        {
            var contact2 = await FindApplicationContactAsync(applicationId, ApplicationContactOptionList.Contact2);
            applicantInfoDto.Contact2 = contact2 == null
                ? new ContactInfoDto()
                : new ContactInfoDto
                {
                    ApplicationId = contact2.ApplicationId,
                    Name = contact2.ContactName,
                    Title = contact2.ContactTitle,
                    Email = contact2.ContactEmail,
                    Phone = contact2.ContactWorkPhone,
                    Phone2 = contact2.ContactMobilePhone
                };
            applicantInfoDto.Contact2.Role = await GetApplicantContactRoleAsync(
                application.ApplicantId, applicantInfoDto.Contact2);
        }
        else
        {
            applicantInfoDto.Contact2 = new ContactInfoDto();
        }

        //-- APPLICANT INFO ADDRESS
        if (await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Location.Default))
        {
            applicantInfoDto.ApplicantAddresses =
                ObjectMapper.Map<List<ApplicantAddress>, List<ApplicantAddressDto>>(application?.Applicant?.ApplicantAddresses?.ToList() ?? []);
        }
        else
        {
            applicantInfoDto.ApplicantAddresses = [];
        }

        return applicantInfoDto;
    }

    [Authorize]
    public async Task<ApplicationApplicantInfoDto> GetApplicantInfoBasicAsync(Guid applicationId)
    {
        var applicantInfo = await applicationRepository.WithBasicDetailsAsync(applicationId);
        if (applicantInfo == null) return new ApplicationApplicantInfoDto();

        return new ApplicationApplicantInfoDto()
        {
            ApplicantId = applicantInfo.Applicant.Id,
            ApplicationFormId = applicantInfo.ApplicationFormId,
            ApplicantName = applicantInfo.Applicant?.ApplicantName ?? string.Empty,
            ApplicationReferenceNo = applicantInfo.ReferenceNo,
            ApplicationStatus = applicantInfo.ApplicationStatus.InternalStatus,
            ExternalStatusVisibility = applicantInfo.ExternalStatusVisibility,
            ApplicationStatusCode = applicantInfo.ApplicationStatus.StatusCode
        };
    }

    [Authorize(UnitySelector.Applicant.UpdatePolicy)]
    public async Task<GrantApplicationDto> UpdatePartialApplicantInfoAsync(
        Guid applicationId,
        PartialUpdateDto<UpdateApplicantInfoDto> input)
    {
        if (input?.Data == null)
            throw new ArgumentNullException(nameof(input), "Input data cannot be null.");

        var application = await applicationRepository.GetAsync(applicationId)
            ?? throw new EntityNotFoundException();

        // Map standard fields
        ObjectMapper.Map(input.Data, application);

        // Applicant summary
        if (input.Data.ApplicantSummary != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Summary.Update))
        {
            await InternalPartialUpdateApplicantSummaryInfoAsync(
                application.Applicant,
                input.Data.ApplicantSummary,
                input.ModifiedFields
            );
        }

        // Contact info
        if (input.Data.ContactInfo != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Contact.Update))
        {
            await CreateOrUpdateContactInfoAsync(
                applicationId,
                application.ApplicantId,
                input.Data.ContactInfo,
                input.ModifiedFields);
        }

        // Signing authority
        if (input.Data.Contact2 != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Authority.Update))
        {
            var contact2 = input.Data.Contact2;
            await CreateOrUpdateContact2Async(applicationId, application.ApplicantId, contact2, input.ModifiedFields);
        }

        // Addresses
        await UpdateAddressIfPresent(applicationId, application.ApplicantId, input.Data.PhysicalAddress, AddressType.PhysicalAddress);
        await UpdateAddressIfPresent(applicationId, application.ApplicantId, input.Data.MailingAddress, AddressType.MailingAddress);

        // Electoral district - explicitly set by the user
        if (input.Data.ElectoralDistrict != null &&
            await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Location.Update))
        {
            // This keeps the electoral district in sync
            application.ApplicantElectoralDistrict = input.Data.ElectoralDistrict;
        }

        // Custom fields
        if (HasValue(input.Data.CustomFields) && input.Data.CorrelationId != Guid.Empty)
        {
            await HandleCustomFieldsAsync(application.Id, input.Data);
        }

        var updatedApplication = await applicationRepository.UpdateAsync(application);
        var result = ObjectMapper.Map<Application, GrantApplicationDto>(updatedApplication);
        ApplicationContactDtoMapper.SetContact2(result,
            await FindApplicationContactAsync(applicationId, ApplicationContactOptionList.Contact2));
        return result;
    }

    private async Task UpdateAddressIfPresent(Guid applicationId, Guid applicantId, UpdateApplicantAddressDto? address, AddressType type)
    {
        if (address == null) return;

        if (await AuthorizationService.IsGrantedAsync(UnitySelector.Applicant.Location.Update))
        {
            address.AddressType = type;
            await CreateOrUpdateApplicantAddress(applicationId, applicantId, address);
        }
    }

    private async Task HandleCustomFieldsAsync(Guid applicationId, UpdateApplicantInfoDto data)
    {
        if (data.WorksheetIds?.Count > 0)
        {
            foreach (var worksheetId in data.WorksheetIds)
            {
                var worksheetCustomFields = ExtractCustomFieldsForWorksheet(data.CustomFields, worksheetId);
                if (worksheetCustomFields.Count == 0) continue;

                var worksheetData = new CustomDataFieldDto
                {
                    WorksheetId = worksheetId,
                    CustomFields = worksheetCustomFields,
                    CorrelationId = data.CorrelationId
                };

                await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.ApplicantInfoUiAnchor, worksheetData);
            }
        }
        else if (data.WorksheetId != Guid.Empty)
        {
            await PublishCustomFieldUpdatesAsync(applicationId, FlexConsts.ApplicantInfoUiAnchor, data);
        }
    }

    private static bool HasValue(object? value)
    {
        return value switch
        {
            null => false,
            string s => !string.IsNullOrWhiteSpace(s),
            JsonElement element => element.ValueKind switch
            {
                JsonValueKind.Object => element.EnumerateObject().Any(),
                JsonValueKind.Array => element.EnumerateArray().Any(),
                JsonValueKind.String => !string.IsNullOrWhiteSpace(element.GetString()),
                JsonValueKind.Number => true,
                JsonValueKind.True => true,
                JsonValueKind.False => true,
                _ => false
            },
            _ => true // any other non-null object (int, bool, DTO, etc.)
        };
    }

    [Authorize(UnitySelector.Applicant.Summary.Update)]
    protected internal async Task<Applicant> PartialUpdateApplicantSummaryInfoAsync(
        Guid applicantId,
        UpdateApplicantSummaryDto applicantSummary,
        List<string>? modifiedFields = default)
    {
        var applicant = await applicantRepository.GetAsync(applicantId) ?? throw new EntityNotFoundException();
        return await InternalPartialUpdateApplicantSummaryInfoAsync(applicant, applicantSummary, modifiedFields);
    }

    private async Task<Applications.Applicant> InternalPartialUpdateApplicantSummaryInfoAsync(
        Applications.Applicant applicant,
        UpdateApplicantSummaryDto applicantSummary,
        List<string>? modifiedFields = default)
    {
        ObjectMapper.Map<UpdateApplicantSummaryDto, Applications.Applicant>(applicantSummary, applicant);

        var modifiedSummaryFields = modifiedFields?
            .Where(f => f.StartsWith("ApplicantSummary.", StringComparison.Ordinal))
            .Select(f => f["ApplicantSummary.".Length..]).ToList() ?? [];

        if (modifiedSummaryFields.Count > 0)
        {
            PropertyHelper.ApplyNullValuesFromDto(applicantSummary, applicant, modifiedSummaryFields);
        }

        return await applicantRepository.UpdateAsync(applicant);
    }

    [Authorize(UnitySelector.Applicant.Contact.Update)]
    protected internal async Task<ApplicationContact> CreateOrUpdateContactInfoAsync(
        Guid applicationId,
        Guid applicantId,
        ContactInfoDto contactInfo,
        List<string>? modifiedFields = null)
    {
        var currentContactInfo = await FindApplicationContactAsync(
            applicationId,
            ApplicationContactOptionList.ContactInformation);
        var existingContactInfoLink = currentContactInfo is null
            ? null
            : await FindApplicantContactLinkAsync(applicantId, currentContactInfo);
        var applicationContact = await UpsertApplicationContactAsync(
            applicationId,
            ApplicationContactOptionList.ContactInformation,
            contactInfo.Name,
            contactInfo.Title,
            contactInfo.Email,
            contactInfo.Phone2,
            contactInfo.Phone,
            BuildModifiedFieldCheck(
                modifiedFields,
                "ContactInfo.Name",
                "ContactInfo.Title",
                "ContactInfo.Email",
                "ContactInfo.Phone2",
                "ContactInfo.Phone"));
        await UpdateApplicantContactRoleAsync(
            applicantId,
            applicationContact,
            contactInfo.Role,
            makePrimaryIfMissing: true,
            existingLink: existingContactInfoLink);
        return applicationContact;
    }

    [Authorize(UnitySelector.Applicant.Authority.Update)]
    protected internal async Task<ApplicationContact> CreateOrUpdateContact2Async(
        Guid applicationId,
        Guid applicantId,
        ContactInfoDto contactInfo,
        List<string>? modifiedFields = null)
    {
        var currentContact = await FindApplicationContactAsync(applicationId, ApplicationContactOptionList.Contact2);
        var existingLink = currentContact is null
            ? null
            : await FindApplicantContactLinkAsync(applicantId, currentContact);
        var applicationContact = await UpsertApplicationContactAsync(
            applicationId,
            ApplicationContactOptionList.Contact2,
            contactInfo.Name,
            contactInfo.Title,
            contactInfo.Email,
            contactInfo.Phone2,
            contactInfo.Phone,
            BuildModifiedFieldCheck(
                modifiedFields,
                "Contact2.Name",
                "Contact2.Title",
                "Contact2.Email",
                "Contact2.Phone2",
                "Contact2.Phone"));
        await UpdateApplicantContactRoleAsync(
            applicantId,
            applicationContact,
            contactInfo.Role,
            makePrimaryIfMissing: false,
            existingLink: existingLink);
        return applicationContact;
    }

    private static Func<int, bool>? BuildModifiedFieldCheck(List<string>? modifiedFields, params string[] fieldNames)
    {
        if (modifiedFields == null || modifiedFields.Count == 0) return null;

        var modified = new HashSet<string>(modifiedFields, StringComparer.OrdinalIgnoreCase);
        if (!fieldNames.Any(modified.Contains)) return null;
        return index => modified.Contains(fieldNames[index]);
    }

    private async Task<ApplicationContact?> FindApplicationContactAsync(Guid applicationId, string contactType)
    {
        return await applicationContactRepository.FirstOrDefaultAsync(c =>
            c.ApplicationId == applicationId && c.ContactType == contactType);
    }

    private async Task<ApplicationContact> UpsertApplicationContactAsync(
        Guid applicationId,
        string contactType,
        string? fullName,
        string? title,
        string? email,
        string? mobilePhone,
        string? workPhone,
        Func<int, bool>? isFieldModified = null)
    {
        var contact = await FindApplicationContactAsync(applicationId, contactType);
        var isNew = contact == null;
        contact ??= new ApplicationContact { ApplicationId = applicationId, ContactType = contactType };

        // Field indexes: 0 name, 1 title, 2 email, 3 mobile phone, 4 work phone.
        // A partial update must only touch fields that were modified; without a
        // modified list, a null value means the field was not part of the payload.
        bool Apply(int field, string? value) => isFieldModified?.Invoke(field) ?? value != null;

        if (Apply(0, fullName)) contact.ContactName = fullName ?? string.Empty;
        if (Apply(1, title)) contact.ContactTitle = title;
        if (Apply(2, email)) contact.ContactEmail = email;
        if (Apply(3, mobilePhone)) contact.ContactMobilePhone = mobilePhone;
        if (Apply(4, workPhone)) contact.ContactWorkPhone = workPhone;

        var savedContact = contact.Id == Guid.Empty
            ? await applicationContactRepository.InsertAsync(contact)
            : await applicationContactRepository.UpdateAsync(contact);

        if (isNew && contactType == ApplicationContactOptionList.ContactInformation
            && (!string.IsNullOrWhiteSpace(savedContact.ContactName)
                || !string.IsNullOrWhiteSpace(savedContact.ContactTitle)
                || !string.IsNullOrWhiteSpace(savedContact.ContactEmail)
                || !string.IsNullOrWhiteSpace(savedContact.ContactMobilePhone)
                || !string.IsNullOrWhiteSpace(savedContact.ContactWorkPhone)))
        {
            var application = await applicationRepository.GetAsync(applicationId);
            await LazyServiceProvider.LazyGetRequiredService<IContactManager>().CreatePrimaryIfMissingAsync(
                "Applicant",
                application.ApplicantId,
                new ContactInput(
                    savedContact.ContactName,
                    savedContact.ContactTitle,
                    savedContact.ContactEmail,
                    null,
                    savedContact.ContactMobilePhone,
                    savedContact.ContactWorkPhone,
                    savedContact.ContactWorkPhoneExtension),
                role: "General");
        }

        return savedContact;
    }

    private async Task<string?> GetApplicantContactRoleAsync(
        Guid applicantId,
        ContactInfoDto contactInfo)
    {
        var link = await FindApplicantContactLinkAsync(
            applicantId,
            contactInfo.Name,
            contactInfo.Title,
            contactInfo.Email,
            contactInfo.Phone2,
            contactInfo.Phone);
        return link?.Role;
    }

    private async Task UpdateApplicantContactRoleAsync(
        Guid applicantId,
        ApplicationContact applicationContact,
        string? role,
        bool makePrimaryIfMissing,
        ContactLink? existingLink = null)
    {
        if (role is null && existingLink is null)
        {
            return;
        }

        var link = existingLink ?? await FindApplicantContactLinkAsync(applicantId, applicationContact);
        var contactManager = LazyServiceProvider.LazyGetRequiredService<IContactManager>();

        if (link is not null)
        {
            var contactRepository = LazyServiceProvider.LazyGetRequiredService<IContactRepository>();
            var existingContact = await contactRepository.GetAsync(link.ContactId);
            await contactManager.UpdateAsync(
                ApplicantEntityType,
                applicantId,
                link.ContactId,
                ToContactInput(applicationContact, existingContact),
                role,
                link.IsPrimary);
            return;
        }

        if (string.IsNullOrWhiteSpace(role)
            || string.IsNullOrWhiteSpace(applicationContact.ContactName))
        {
            return;
        }

        var contactLinkRepository = LazyServiceProvider.LazyGetRequiredService<IContactLinkRepository>();
        var hasPrimary = await contactLinkRepository.AnyAsync(link =>
            link.RelatedEntityType == ApplicantEntityType
            && link.RelatedEntityId == applicantId
            && link.IsActive
            && link.IsPrimary);

        await contactManager.CreateAsync(
            ApplicantEntityType,
            applicantId,
            ToContactInput(applicationContact),
            role,
            isPrimary: makePrimaryIfMissing && !hasPrimary);
    }

    private async Task<ContactLink?> FindApplicantContactLinkAsync(
        Guid applicantId,
        ApplicationContact applicationContact) =>
        await FindApplicantContactLinkAsync(
            applicantId,
            applicationContact.ContactName,
            applicationContact.ContactTitle,
            applicationContact.ContactEmail,
            applicationContact.ContactMobilePhone,
            applicationContact.ContactWorkPhone);

    private async Task<ContactLink?> FindApplicantContactLinkAsync(
        Guid applicantId,
        string? name,
        string? title,
        string? email,
        string? mobilePhone,
        string? workPhone)
    {
        var contactLinkRepository = LazyServiceProvider.LazyGetRequiredService<IContactLinkRepository>();
        var contactRepository = LazyServiceProvider.LazyGetRequiredService<IContactRepository>();
        var contactLinks = await contactLinkRepository.GetQueryableAsync();
        var contacts = await contactRepository.GetQueryableAsync();

        return await AsyncExecuter.FirstOrDefaultAsync(
            from link in contactLinks
            join contact in contacts on link.ContactId equals contact.Id
            where link.RelatedEntityType == ApplicantEntityType
                  && link.RelatedEntityId == applicantId
                  && link.IsActive
                  && contact.Name == name
                  && contact.Title == title
                  && contact.Email == email
                  && contact.MobilePhoneNumber == mobilePhone
                  && contact.WorkPhoneNumber == workPhone
            orderby link.IsPrimary descending
            select link);
    }

    private static ContactInput ToContactInput(ApplicationContact contact, Contact? existingContact = null) =>
        new(
            contact.ContactName,
            contact.ContactTitle,
            contact.ContactEmail,
            existingContact?.HomePhoneNumber,
            contact.ContactMobilePhone,
            contact.ContactWorkPhone,
            string.IsNullOrWhiteSpace(existingContact?.WorkPhoneExtension)
                ? contact.ContactWorkPhoneExtension
                : existingContact.WorkPhoneExtension);


    [Authorize(UnitySelector.Applicant.Location.Update)]
    protected internal async Task CreateOrUpdateApplicantAddress(Guid applicationId, Guid applicantId, UpdateApplicantAddressDto updatedAddress)
    {
        var applicantAddresses = await applicantAddressRepository.FindByApplicantIdAndApplicationIdAsync(applicantId, applicationId);

        var dbAddress = applicantAddresses.Find(a => a.AddressType == updatedAddress.AddressType)
            ?? new ApplicantAddress { ApplicantId = applicantId, AddressType = updatedAddress.AddressType, ApplicationId = applicationId };

        ObjectMapper.Map(updatedAddress, dbAddress);

        if (dbAddress.Id == Guid.Empty)
            await applicantAddressRepository.InsertAsync(dbAddress);
        else
            await applicantAddressRepository.UpdateAsync(dbAddress);       
    }

    protected virtual async Task PublishCustomFieldUpdatesAsync(Guid applicationId, string uiAnchor, CustomDataFieldDto input)
    {
        if (await FeatureChecker.IsEnabledAsync("Unity.Flex"))
        {
            if (input.CorrelationId != Guid.Empty)
            {
                await localEventBus.PublishAsync(new PersistWorksheetIntanceValuesEto()
                {
                    InstanceCorrelationId = applicationId,
                    InstanceCorrelationProvider = CorrelationConsts.Application,
                    SheetCorrelationId = input.CorrelationId,
                    SheetCorrelationProvider = CorrelationConsts.FormVersion,
                    UiAnchor = uiAnchor,
                    CustomFields = input.CustomFields,
                    WorksheetId = input.WorksheetId
                });
            }
            else
            {
                Logger.LogError("Unable to resolve for version");
            }
        }
    }

    public async Task<bool> GetSupplierNameMatchesCheck(Guid applicantId, string? supplierName)
    {
        if (string.IsNullOrWhiteSpace(supplierName)) return true;

        var applicant = await applicantRepository.GetAsync(applicantId) ?? throw new EntityNotFoundException();
        var normalizedSupplierName = supplierName?.Trim();
        var organizationName = applicant.OrgName?.Trim();
        var nonRegisteredOrganizationName = applicant.NonRegOrgName?.Trim();

        if (string.IsNullOrEmpty(organizationName) && string.IsNullOrEmpty(nonRegisteredOrganizationName))
        {
            return true;
        }

        return string.Equals(normalizedSupplierName, organizationName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedSupplierName, nonRegisteredOrganizationName, StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, object> ExtractCustomFieldsForWorksheet(JsonElement customFields, Guid worksheetId)
    {
        var worksheetSuffix = $".{worksheetId}";

        return customFields.EnumerateObject()
            .Where(property => property.Name.EndsWith(worksheetSuffix))
            .ToDictionary(
                property => property.Name[..^worksheetSuffix.Length],
                property => property.Value.ValueKind == JsonValueKind.String
                    ? (object)property.Value.GetString()!
                    : string.Empty
            );
    }
}
