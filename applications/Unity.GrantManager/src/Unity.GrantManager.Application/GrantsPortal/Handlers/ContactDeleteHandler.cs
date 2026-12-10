using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Unity.GrantManager.Contacts;
using Unity.GrantManager.GrantsPortal.Messages;
using Unity.GrantManager.GrantsPortal.Notifications;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace Unity.GrantManager.GrantsPortal.Handlers;

public class ContactDeleteHandler(
    IContactRepository contactRepository,
    IContactLinkRepository contactLinkRepository,
    IApplicantUpdateNotificationService notificationService,
    ILogger<ContactDeleteHandler> logger) : IPortalCommandHandler, ITransientDependency
{
    public string DataType => "CONTACT_DELETE_COMMAND";

    [UnitOfWork]
    public virtual async Task<string> HandleAsync(PluginDataPayload payload)
    {
        var contactId = Guid.Parse(payload.ContactId ?? throw new ArgumentException("contactId is required"));

        logger.LogInformation("Deleting contact {ContactId} for profile {ProfileId}", contactId, payload.ProfileId);

        // Delete all contact links first (FK dependency)
        var links = await contactLinkRepository.GetListAsync(cl => cl.ContactId == contactId);
        var contact = await contactRepository.FindAsync(contactId);
        var deletedDetails = contact == null ? [] : links
            .Where(link => link.RelatedEntityType == "Applicant" && link.IsActive)
            .Select(link => (ApplicantId: link.RelatedEntityId,
                Details: ApplicantUpdateDetails.ContactCreated(contact, link, null) with { IsDeletion = true }))
            .ToArray();
        if (links.Count > 0)
        {
            await contactLinkRepository.DeleteManyAsync(links);
        }

        // Delete the contact
        if (contact != null)
        {
            await contactRepository.DeleteAsync(contact);
        }
        foreach (var deleted in deletedDetails)
        {
            await notificationService.QueueAsync(deleted.ApplicantId, deleted.Details);
        }

        logger.LogInformation("Contact {ContactId} deleted successfully", contactId);
        return "Contact deleted successfully";
    }
}
