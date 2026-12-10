using System.Collections.Generic;

namespace Unity.GrantManager.GrantApplications;

public static class ApplicationContactOptionList
{
    public const string ContactInformation = "CONTACT_INFORMATION";
    public const string Contact2Information = "CONTACT2_INFORMATION";
    public const string Contact2 = "CONTACT2";
    public const string AdditionalContact2 = "ADDITIONAL_SIGNING_AUTHORITY";
    public const string AdditionalContact = "ADDITIONAL_CONTACT";

    public static Dictionary<string, string> ContactTypeList => new() {
        { AdditionalContact2, "Additional Signing Authority" },
        { AdditionalContact, "Additional Contact" }
    };

    public static Dictionary<string, string> ContactTypeDisplayList => new()
    {
        { ContactInformation, "Contact #1" },
        { Contact2Information, "Contact #2" },
        { Contact2, "Contact #2" },
        { AdditionalContact2, "Additional Signing Authority" },
        { AdditionalContact, "Additional Contact" }
    };
}
