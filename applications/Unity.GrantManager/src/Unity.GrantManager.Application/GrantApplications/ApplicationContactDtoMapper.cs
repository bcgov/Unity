using Unity.GrantManager.Applications;

namespace Unity.GrantManager.GrantApplications;

public static class ApplicationContactDtoMapper
{
    public static void SetContact2(GrantApplicationDto destination, ApplicationContact? contact)
    {
        destination.Contact2Name = contact?.ContactName;
        destination.Contact2Title = contact?.ContactTitle;
        destination.Contact2Email = contact?.ContactEmail;
        destination.Contact2BusinessPhone = contact?.ContactWorkPhone;
        destination.Contact2CellPhone = contact?.ContactMobilePhone;
    }
}
