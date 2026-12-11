using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Unity.GrantManager.Applications;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.GrantsPortal.Messages;
using Unity.GrantManager.GrantsPortal.Messages.Commands;
using Unity.GrantManager.GrantsPortal.Notifications;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace Unity.GrantManager.GrantsPortal.Handlers;

public class AddressEditHandler(
    IApplicantAddressRepository applicantAddressRepository,
    IApplicantAddressManager applicantAddressManager,
    IApplicantUpdateNotificationService notificationService,
    ILogger<AddressEditHandler> logger) : IPortalCommandHandler, ITransientDependency
{
    public string DataType => "ADDRESS_EDIT_COMMAND";

    [UnitOfWork]
    public virtual async Task<string> HandleAsync(PluginDataPayload payload)
    {
        var addressId = Guid.Parse(payload.AddressId ?? throw new ArgumentException("addressId is required"));
        var innerData = payload.Data?.ToObject<AddressEditData>()
                        ?? throw new ArgumentException("Address data is required");

        logger.LogInformation("Editing address {AddressId} for profile {ProfileId}", addressId, payload.ProfileId);

        var address = await applicantAddressRepository.GetAsync(addressId);

        var previousAddressType = address.AddressType;
        var wasPrimary = address.IsFlaggedPrimary();
        var previousDetails = ApplicantUpdateDetails.AddressCreated(address, wasPrimary);

        address.Street = innerData.Street;
        address.Street2 = innerData.Street2;
        address.Unit = innerData.Unit;
        address.City = innerData.City;
        address.Province = innerData.Province;
        address.Postal = innerData.PostalCode;
        address.Country = innerData.Country;
        address.AddressType = AddressTypeMapper.FromPortalValue(innerData.AddressType);
        address.SetPrimaryFlag(innerData.IsPrimary);

        if (address.ApplicantId.HasValue)
        {
            await applicantAddressManager.ApplyPrimaryScopeAsync(
                address.ApplicantId.Value,
                addressId,
                previousAddressType,
                address.AddressType,
                wasPrimary,
                innerData.IsPrimary);
        }

        await applicantAddressRepository.UpdateAsync(address);
        if (address.ApplicantId.HasValue)
        {
            await notificationService.QueueAsync(address.ApplicantId.Value,
                ApplicantUpdateDetails.Compare(previousDetails,
                    ApplicantUpdateDetails.AddressCreated(address, address.IsFlaggedPrimary())));
        }

        logger.LogInformation("Address {AddressId} updated successfully", addressId);
        return "Address updated successfully";
    }
}
