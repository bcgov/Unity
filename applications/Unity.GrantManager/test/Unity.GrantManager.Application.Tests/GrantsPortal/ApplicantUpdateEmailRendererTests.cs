using System;
using Shouldly;
using Unity.GrantManager.GrantsPortal.Notifications;
using Xunit;

namespace Unity.GrantManager.GrantsPortal;

public class ApplicantUpdateEmailRendererTests
{
    [Fact]
    public void ShouldEncodeAllDynamicContentAndShowOldAndNewValues()
    {
        var applicantId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var details = new ApplicantUpdateDetails("Applicant Information",
            [new("Organization <name>", "<script>changed</script>", "Old & name"), new("Status", null, "Active")], true);

        var html = ApplicantUpdateEmailRenderer.Render("https://unity.example.test/", tenantId, applicantId,
            "APP<&>", "Applicant <name>", new DateTime(2025, 7, 1, 12, 0, 0, DateTimeKind.Utc), details);

        html.ShouldContain("Applicant &lt;name&gt;");
        html.ShouldContain("Organization &lt;name&gt;");
        html.ShouldContain("Old &amp; name");
        html.ShouldContain("&lt;script&gt;changed&lt;/script&gt;");
        html.ShouldNotContain("<script>");
        html.ShouldContain("Previous value");
        html.ShouldContain("New value");
        html.ShouldContain(">Active</td>");
        html.ShouldContain(">Not provided</td>");
        html.ShouldContain($"href=\"https://unity.example.test/GrantApplicants/Details?ApplicantId={applicantId}&amp;TenantId={tenantId}\"");
        html.ShouldContain(">APP&lt;&amp;&gt;</a>");
    }

    [Fact]
    public void ShouldUsePublicLogoWithoutChangingLocalApplicantLinks()
    {
        var tenantId = Guid.NewGuid();
        var applicantId = Guid.NewGuid();
        var html = ApplicantUpdateEmailRenderer.Render("https://localhost:44342/", tenantId, applicantId,
            "APP-123", "Applicant", DateTime.UtcNow,
            [new("Contact", [new("Email address", "new@example.test", "old@example.test")], true)]);

        html.ShouldContain($"href=\"https://localhost:44342/GrantApplicants/Details?ApplicantId={applicantId}&amp;TenantId={tenantId}\"");
        html.ShouldNotContain("{{");
        html.ShouldNotContain("https://localhost:44342/images/");
    }
}
