using System;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Unity.Notifications.Emails;
using Unity.Notifications.Permissions;
using Unity.Notifications.Templates;
using Xunit;

namespace Unity.Notifications;

/// <summary>
/// Edit Email Templates sits under Tenant Management -> Notifications, not under Notifications -> Email.
/// The template editor's shared lookups must therefore accept either permission, while template
/// writes stay limited to Edit Email Templates.
/// </summary>
public class TemplateEditorAuthorizationTests
{
    [Theory]
    [InlineData(typeof(TemplateService), nameof(TemplateService.GetTemplatesByTenant))]
    [InlineData(typeof(TemplateService), nameof(TemplateService.GetTemplateById))]
    [InlineData(typeof(TemplateService), nameof(TemplateService.GetTemplateByName))]
    [InlineData(typeof(TemplateService), nameof(TemplateService.GetTemplateTypes))]
    [InlineData(typeof(TemplateService), nameof(TemplateService.GetTemplateVariables))]
    [InlineData(typeof(EmailLogAttachmentAppService), nameof(EmailLogAttachmentAppService.DeleteAsync))]
    [InlineData(typeof(EmailLogAttachmentAppService), nameof(EmailLogAttachmentAppService.UploadAsync))]
    public void Should_Accept_Email_Users_Or_Template_Editors_For_Shared_Template_Operations(Type service, string method)
    {
        PoliciesOf(service, method).ShouldBe([NotificationsPolicies.EmailOrTemplate]);
    }

    [Theory]
    [InlineData(nameof(TemplateService.CreateAsync))]
    [InlineData(nameof(TemplateService.UpdateTemplate))]
    [InlineData(nameof(TemplateService.DeleteTemplate))]
    public void Should_Require_Edit_Email_Templates_For_Template_Writes(string method)
    {
        PoliciesOf(typeof(TemplateService), method).ShouldBe([NotificationsPermissions.Email.Template.Default]);
    }

    private static string?[] PoliciesOf(Type service, string method) =>
        [.. service.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == method && m.DeclaringType == service)
            .ShouldHaveSingleItem()
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(attribute => attribute.Policy)];
}
