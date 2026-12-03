using System.Text.Json.Serialization;

namespace Unity.Notifications.Emails;

/// <summary>
/// The context an email was sent from, shown as the "Classification" column on the Notification List.
/// Independent of <see cref="EmailType"/> (how the email was originated) and <see cref="RecipientType"/>
/// (who received it).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EmailClassification
{
    // Tied to a grant application workflow: form-level and application-level notifications,
    // application comment tagging, and payment emails (FSB-AP batch, CAS payment failure summary).
    Application,

    // Tied to an applicant profile rather than an application: applicant-level notifications,
    // applicant comment tagging, and portal applicant-update notifications.
    Applicant
}
