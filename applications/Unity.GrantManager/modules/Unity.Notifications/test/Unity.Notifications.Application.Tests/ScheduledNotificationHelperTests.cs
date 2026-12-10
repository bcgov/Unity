using System;
using System.Collections.Generic;
using Shouldly;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Events;
using Unity.Notifications.Templates;
using Xunit;

namespace Unity.Notifications.Events;

public class ScheduledNotificationHelperTests
{
    [Fact]
    public void BuildTokenValues_ForApplicantTemplate_ContainsOnlyApplicantScopedValues()
    {
        var applicant = new Applicant
        {
            ApplicantName = "Northwind Society",
            UnityApplicantId = "APP-123",
            OrgName = "Northwind Society",
            Sector = "Technology"
        };
        var application = new Application
        {
            Applicant = applicant,
            ProjectName = "Application-only project"
        };

        var values = ScheduledNotificationHelper.BuildTokenValues(application, contactInfo: null, TemplateTypes.Applicant);

        values["applicant_name"].ShouldBe("Northwind Society");
        values["organization_name"].ShouldBe("Northwind Society");
        values["applicant_id"].ShouldBe("APP-123");
        values["today_date"].ShouldNotBeNullOrWhiteSpace();
        values.Count.ShouldBe(4);
        values.ShouldNotContainKey("sector");
        values.ShouldNotContainKey("project_name");
        values.ShouldNotContainKey("submission_number");
        values.ShouldNotContainKey("approved_amount");
    }

    [Fact]
    public void BuildTokenValues_ForApplicationTemplate_PreservesApplicationValues()
    {
        var application = new Application
        {
            Applicant = new Applicant { ApplicantName = "Northwind Society" },
            ProjectName = "Community technology project",
            ReferenceNo = "APP-456",
            RequestedAmount = 1250m,
            UnityApplicationId = "UNITY-456"
        };

        var values = ScheduledNotificationHelper.BuildTokenValues(application, contactInfo: null);

        values["applicant_name"].ShouldBe("Northwind Society");
        values["organization_name"].ShouldBeEmpty();
        values["applicant_id"].ShouldBeEmpty();
        values["today_date"].ShouldNotBeNullOrWhiteSpace();
        values["project_name"].ShouldBe("Community technology project");
        values["submission_number"].ShouldBe("APP-456");
        values["requested_amount"].ShouldBe("$1,250.00");
        values["unity_application_id"].ShouldBe("UNITY-456");
    }

    [Fact]
    public void BuildTokenValues_ForDeclinedApplication_MapsDisplayDeclineRationale()
    {
        var application = new Application
        {
            Applicant = new Applicant { ApplicantName = "VelangTest2", OrgName = "DEC DESIGN" },
            ApplicationStatus = new ApplicationStatus { InternalStatus = "Declined" },
            ApplicationForm = new ApplicationForm { Category = "Community" },
            ReferenceNo = "SUB-123",
            DeclineRational = "INELIGIBLE_PROJECT",
            ProjectName = "Test project",
            RequestedAmount = 1000m,
            UnityApplicationId = "UNITY-123"
        };
        var contactInfo = new ApplicationContact { ContactName = "Test Contact", ContactTitle = "Director" };

        var values = ScheduledNotificationHelper.BuildTokenValues(application, contactInfo);

        values["applicant_name"].ShouldBe("VelangTest2");
        values["organization_name"].ShouldBe("DEC DESIGN");
        values["decline_rationale"].ShouldBe("Ineligible Project");
        values["status"].ShouldBe("Declined");
        values["contact_name"].ShouldBe("Test Contact");
        values["contact_full_name"].ShouldBe("Test Contact");
        ScheduledNotificationHelper.RenderTemplate("{{contact_name}} / {{contact_full_name}}", values)
            .ShouldBe("Test Contact / Test Contact");
        values["contact_title"].ShouldBe("Director");
        values["category"].ShouldBe("Community");
        values["submission_number"].ShouldBe("SUB-123");
        values["unity_application_id"].ShouldBe("UNITY-123");
    }

    [Fact]
    public void BuildTokenValues_UsesContactTwoAndDoesNotExposeOldTokens()
    {
        var application = new Application();
        var contact2 = new ApplicationContact { ContactName = "Contact Two", ContactTitle = "Director" };

        var values = ScheduledNotificationHelper.BuildTokenValues(application, null, contact2Info: contact2);

        values["contact2_name"].ShouldBe("Contact Two");
        values["contact2_full_name"].ShouldBe("Contact Two");
        values["contact2_title"].ShouldBe("Director");
        values.ShouldNotContainKey("signing_authority_full_name");
        values.ShouldNotContainKey("signing_authority_title");
        ScheduledNotificationHelper.RenderTemplate("{{contact2_name}} - {{contact2_full_name}} - {{contact2_title}}", values)
            .ShouldBe("Contact Two - Contact Two - Director");
    }

    [Fact]
    public void BuildTokenValues_UsesEmptyValuesWhenContactTwoIsMissing()
    {
        var application = new Application();

        var values = ScheduledNotificationHelper.BuildTokenValues(application, null);

        values["contact2_name"].ShouldBeEmpty();
        values["contact2_full_name"].ShouldBeEmpty();
        values["contact2_title"].ShouldBeEmpty();
    }

    [Fact]
    public void BuildTokenValues_ForApplicantTemplate_RendersMissingOptionalValuesAsEmpty()
    {
        var application = new Application
        {
            Applicant = new Applicant()
        };

        var values = ScheduledNotificationHelper.BuildTokenValues(application, contactInfo: null, TemplateTypes.Applicant);

        values["organization_name"].ShouldBeEmpty();
        values["applicant_name"].ShouldBeEmpty();
        values["applicant_id"].ShouldBeEmpty();
        values["today_date"].ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void RenderTemplate_ReplacesKnownTokensAndLeavesUnknownTokensUntouched()
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["applicant_name"] = "Northwind Society"
        };

        var rendered = ScheduledNotificationHelper.RenderTemplate(
            "Hello {{applicant_name}}. Reference: {{unknown_token}}.",
            values);

        rendered.ShouldBe("Hello Northwind Society. Reference: {{unknown_token}}.");
    }

    [Fact]
    public void EmailTemplate_DefaultsToApplicationType()
    {
        var template = new EmailTemplate(
            Guid.NewGuid(),
            "Applicant welcome",
            string.Empty,
            "Welcome",
            string.Empty,
            "<p>Welcome</p>",
            "notifications@example.com");

        template.TemplateType.ShouldBe(TemplateTypes.Application);
    }
}