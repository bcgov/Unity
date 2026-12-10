using System.Collections.Generic;
using System.Linq;

namespace Unity.GrantManager.ApplicantProfile;

/// <summary>
/// Canonical set of contact role/type options used by the applicant profile
/// and application contact UIs. Mirrors the options defined by the Applicant Portal.
/// </summary>
public static class ApplicantContactRoleOptions
{
    /// <summary>Machine key used when storing a contact's selected type.</summary>
    public static readonly IReadOnlyList<ApplicantContactRoleOption> Options =
    [
        new("AdditionalContact", "Additional Contact"),
        new("Contact2",  "Additional Signing Authority"),
        new("Executive",         "Executive"),
        new("Financial",         "Financial Officer"),
        new("General",           "General"),
    ];

    private static readonly IReadOnlyList<ApplicantContactRoleOption> LegacyOptions =
    [
        new("SigningAuthority", "Additional Signing Authority"),
        new("Primary", "Primary Contact")
    ];

    public static readonly IReadOnlyList<ApplicantContactRoleOption> DisplayOptions =
        Options.Concat(LegacyOptions).ToArray();

    public static IReadOnlyList<ApplicantContactRoleOption> ForExistingRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role) || Options.Any(option => option.Value == role))
        {
            return Options;
        }

        var existing = LegacyOptions.FirstOrDefault(option => option.Value == role)
            ?? new ApplicantContactRoleOption(role, role);
        return Options.Append(existing).ToArray();
    }

    public static string? GetLabel(string? role) =>
        string.IsNullOrWhiteSpace(role)
            ? null
            : ForExistingRole(role).First(option => option.Value == role).Label;
}

/// <summary>Applicant contact role option (code + human-readable label).</summary>
/// <param name="Value">The role key stored in <see cref="Contacts.ContactLink.Role"/>.</param>
/// <param name="Label">The label displayed in the UI.</param>
public record ApplicantContactRoleOption(string Value, string Label);
