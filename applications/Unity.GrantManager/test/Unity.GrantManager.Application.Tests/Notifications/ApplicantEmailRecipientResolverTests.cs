using System;
using Shouldly;
using Unity.GrantManager.ApplicantProfile.ProfileData;
using Xunit;

namespace Unity.GrantManager.Notifications;

public class ApplicantEmailRecipientResolverTests
{
    [Fact]
    public void Should_UseTheDisplayedPrimaryIncludingAnInferredPrimary()
    {
        var contacts = new[]
        {
            new ContactInfoItemDto { Email = "other@example.test" },
            new ContactInfoItemDto { IsPrimary = true, IsPrimaryInferred = true, Email = "primary@example.test", ContactType = "Application" }
        };
        ApplicantEmailRecipientResolver.Resolve("ApplicationContact", contacts).ShouldBe("primary@example.test");
    }

    [Theory]
    [InlineData("Contact2")]
    [InlineData("CONTACT2")]
    [InlineData("ADDITIONAL_CONTACT2")]
    [InlineData("Additional Signing Authority")]
    public void Should_ResolveContact2RoleVariants(string role)
    {
        var contacts = new[]
        {
            new ContactInfoItemDto { Email = "signer@example.test", Role = role },
            new ContactInfoItemDto { Email = "other@example.test", Role = "General" }
        };
        ApplicantEmailRecipientResolver.Resolve("Contact2", contacts).ShouldBe("signer@example.test");
    }

    [Theory]
    [InlineData("ADDITIONAL_CONTACT")]
    [InlineData("Additional Contact")]
    [InlineData("ADDITIONAL_CONTACT2")]
    [InlineData("Additional Signing Authority")]
    public void Should_ResolveAdditionalContactRoleVariants(string role)
    {
        var contacts = new[]
        {
            new ContactInfoItemDto { Email = "additional@example.test", Role = role },
            new ContactInfoItemDto { Email = "other@example.test", Role = "General" }
        };
        ApplicantEmailRecipientResolver.Resolve("AdditionalContact", contacts).ShouldBe("additional@example.test");
    }

    [Fact]
    public void Should_IncludeBothAdditionalContactTypes()
    {
        var contacts = new[]
        {
            new ContactInfoItemDto { Email = "additional@example.test", Role = "Additional Contact" },
            new ContactInfoItemDto { Email = "signer@example.test", Role = "Additional Signing Authority" },
            new ContactInfoItemDto { Email = "other@example.test", Role = "General" }
        };
        ApplicantEmailRecipientResolver.Resolve("AdditionalContact", contacts)
            .ShouldBe("additional@example.test; signer@example.test");
    }

    [Fact]
    public void Should_DeduplicateContactsAndExplicitAddresses()
    {
        var contacts = new[]
        {
            new ContactInfoItemDto { IsPrimary = true, Email = " signer@example.test ", Role = "Contact2" },
            new ContactInfoItemDto { Email = "SIGNER@example.test", Role = "Additional Signing Authority" },
            new ContactInfoItemDto { Email = "second@example.test", Role = "Contact2" }
        };
        ApplicantEmailRecipientResolver.Resolve("ApplicationContact,Contact2,signer@example.test", contacts)
            .ShouldBe("signer@example.test; second@example.test");
    }

    [Fact]
    public void Should_LeaveUnresolvedRecipientsBlank()
    {
        ApplicantEmailRecipientResolver.Resolve("ApplicationContact,Contact2", Array.Empty<ContactInfoItemDto>()).ShouldBeEmpty();
        ApplicantEmailRecipientResolver.Resolve("ApplicationContact", [new ContactInfoItemDto { IsPrimary = true, Email = "invalid" }]).ShouldBeEmpty();
    }
}
