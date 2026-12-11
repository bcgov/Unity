using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Web.Controllers;
using Unity.Notifications.Emails;
using Unity.Notifications.Permissions;
using Unity.Notifications.Templates;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Xunit;

namespace Unity.GrantManager.Components;

public class FormNotificationsApiControllerAuthorizationTests
{
    private static string[] PoliciesOf(string actionName) =>
        typeof(FormNotificationsApiController).GetMethod(actionName)!
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(a => a.Policy!)
            .ToArray();

    [Theory]
    [InlineData(nameof(FormNotificationsApiController.CanDeleteTemplate))]
    [InlineData(nameof(FormNotificationsApiController.GetTemplateNotificationPlans))]
    public void Should_Authorize_Template_Editors_For_Template_Preflights(string actionName)
    {
        PoliciesOf(actionName).ShouldBe([NotificationsPermissions.Email.Template.Default]);
    }

    [Fact]
    public void Should_Authorize_Recipients_For_Email_Users_And_Template_Editors()
    {
        PoliciesOf(nameof(FormNotificationsApiController.GetRecipients))
            .ShouldBe([NotificationsPolicies.EmailOrTemplate]);
    }

    [Fact]
    public void Should_Authorize_Schedule_Actions_With_Notification_Email_Permissions()
    {
        PoliciesOf(nameof(FormNotificationsApiController.GetForForm))
            .ShouldBe([NotificationsPermissions.Email.NotificationsTab]);
        PoliciesOf(nameof(FormNotificationsApiController.CreateForForm))
            .ShouldBe([NotificationsPermissions.Email.ScheduleCreate]);
        PoliciesOf(nameof(FormNotificationsApiController.UpdateForForm))
            .ShouldBe([NotificationsPermissions.Email.ScheduleCreate]);
        PoliciesOf(nameof(FormNotificationsApiController.Delete))
            .ShouldBe([NotificationsPermissions.Email.ScheduleDelete]);
        PoliciesOf(nameof(FormNotificationsApiController.CancelNotification))
            .ShouldBe([NotificationsPermissions.Email.ScheduleCancel]);
    }

    [Fact]
    public async Task Should_Not_Use_Schedule_List_For_Template_Preflights()
    {
        var service = NSubstitute.Substitute.For<Notifications.IAutomatedNotificationAppService>();
        var templateId = Guid.NewGuid();
        service.GetTemplateReferencesAsync(templateId).Returns(
        [
            new Notifications.TemplateNotificationReferenceDto { TriggerType = "Event", TriggerDetail = "Approved", IsActive = true }
        ]);
        var controller = new FormNotificationsApiController(
            null!, null!, null!, service, null!, null!, null!, null!, null!, null!, null!, null!);

        var result = await controller.CanDeleteTemplate(templateId);

        result.Result.ShouldBeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();
        await service.DidNotReceiveWithAnyArgs().GetListAsync(default!);
        await service.Received(1).GetTemplateReferencesAsync(templateId);
    }

    [Theory]
    [InlineData("Contact2")]
    [InlineData("SigningAuthority")]
    public async Task Should_Resolve_Current_And_Legacy_Contact2_Recipients(string recipient)
    {
        var templateId = Guid.NewGuid();
        var applicationId = Guid.NewGuid();
        var templates = Substitute.For<ITemplateService>();
        templates.GetTemplateById(templateId).Returns(new EmailTemplate(templateId, "Test", "", "", "", "", "")
        {
            RecipientCategory = "External",
            RecipientIdentifier = recipient
        });
        var applications = Substitute.For<IGrantApplicationAppService>();
        applications.GetAsync(applicationId).Returns(new GrantApplicationDto { Contact2Email = "contact2@example.invalid" });
        var permissions = Substitute.For<IPermissionChecker>();
        permissions.IsGrantedAsync(Arg.Any<string>()).Returns(true);
        var features = Substitute.For<IFeatureChecker>();
        features.IsEnabledAsync("Unity.Notifications").Returns(true);
        var access = new EmailComposerAccessChecker(null!, null!, null!,
            Substitute.For<IApplicationRepository>(), permissions, features, null!, null!);
        var controller = new FormNotificationsApiController(
            null!, null!, templates, null!, null!, null!, null!, null!, applications, null!, null!, access);

        var result = (await controller.GetResolvedTemplateRecipients(templateId, applicationId))
            .Result.ShouldBeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();
        result.Value.ShouldBeOfType<ResolvedRecipientsDto>().EmailTo.ShouldBe("contact2@example.invalid");
    }
}
