using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Unity.Modules.Shared.Permissions;
using Unity.Notifications.EmailNotifications;
using Volo.Abp.AspNetCore.Security.Claims;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Unity.GrantManager.Pages;

[Collection(WebTestCollection.Name)]
public class OffHoursAccessSettingsPageTests(WebTestFixture fixture)
{
    private const string PageUrl = "/Settings/UnityAdmin";

    [Fact]
    public async Task Should_Save_Valid_Settings_And_Reject_Invalid_Ones()
    {
        var emails = Substitute.For<IEmailNotificationService>();
        emails.SendEmailNotification(Arg.Any<EmailMessageParams>(), Arg.Any<string?>())
            .Returns(_ => new HttpResponseMessage(HttpStatusCode.Created), _ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        await using var factory = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(AdminAuthenticationHandler.Scheme)
                .AddScheme<AuthenticationSchemeOptions, AdminAuthenticationHandler>(AdminAuthenticationHandler.Scheme, null);

            // The test base replaces the signed-in user with a fake one that has no roles
            services.Replace(ServiceDescriptor.Singleton<ICurrentPrincipalAccessor, HttpContextCurrentPrincipalAccessor>());

            // Dynamic claims would sign out a user that is not in the database
            services.PostConfigure<AbpClaimsPrincipalFactoryOptions>(options => options.IsDynamicClaimsEnabled = false);
            services.Replace(ServiceDescriptor.Singleton(emails));
        }));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new System.Uri("https://localhost")
        });

        var initial = await GetAsync(client);
        initial.ShouldNotContain("access-logs-menu-item");
        client.DefaultRequestHeaders.Add(AdminAuthenticationHandler.OperationsHeader, "true");
        var operations = await GetAsync(client);
        operations.ShouldContain("id=\"access-logs-menu-item\"");
        operations.ShouldContain("id=\"AccessLogsTable\"");
        client.DefaultRequestHeaders.Remove(AdminAuthenticationHandler.OperationsHeader);

        initial.ShouldContain("grantmanagementsupport@gov.bc.ca");
        initial.ShouldContain("value=\"06:00\"");
        initial.ShouldContain("value=\"18:00\"");
        initial.ShouldContain("data-open=\"false\"");
        Regex.Count(initial, "name=\"OffHoursAccess.WorkingDays\"[^>]*checked").ShouldBe(5);

        var saved = await PostAsync(client, initial, "05:00", "17:00", "tester@example.com");
        saved.ShouldContain("Off-hours access settings saved.");
        saved.ShouldContain("data-open=\"true\"");
        saved.ShouldContain("value=\"05:00\"");
        saved.ShouldContain("tester@example.com");
        Regex.Count(saved, "name=\"OffHoursAccess.WorkingDays\"[^>]*checked").ShouldBe(1);

        var rejected = await PostAsync(client, saved, "05:00", "17:00", "not-an-email");
        WebUtility.HtmlDecode(rejected).ShouldContain("\"not-an-email\" is not a valid email address.");
        rejected.ShouldContain("data-open=\"true\"");

        var current = await GetAsync(client);
        current.ShouldContain("tester@example.com");

        (await PostTestReportAsync(client, current)).ShouldContain("Test report sent.");
        await emails.Received(1).SendEmailNotification(
            Arg.Is<EmailMessageParams>(email => email.EmailTo == "tester@example.com"), "html");
        (await PostTestReportAsync(client, current)).ShouldContain("The report could not be sent.");
    }

    private static async Task<string> GetAsync(HttpClient client)
    {
        var response = await client.GetAsync(PageUrl, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, html);
        response.RequestMessage!.RequestUri!.AbsolutePath.ShouldBe(PageUrl);
        return html;
    }

    private static Task<string> PostTestReportAsync(HttpClient client, string page)
    {
        return PostFormAsync(client, page, "OffHoursTestReport", []);
    }

    private static Task<string> PostAsync(HttpClient client, string page, string start, string end, string recipients)
    {
        return PostFormAsync(client, page, "OffHoursAccess", new Dictionary<string, string>
        {
            ["OffHoursAccess.RecordingEnabled"] = "true",
            ["OffHoursAccess.RegularHoursStart"] = start,
            ["OffHoursAccess.RegularHoursEnd"] = end,
            ["OffHoursAccess.WorkingDays"] = "Monday",
            ["OffHoursAccess.WeeklyReportEnabled"] = "true",
            ["OffHoursAccess.ReportDay"] = "Friday",
            ["OffHoursAccess.ReportTime"] = "09:15",
            ["OffHoursAccess.ReportRecipients"] = recipients
        });
    }

    private static async Task<string> PostFormAsync(HttpClient client, string page, string handler, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] =
            Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using var content = new FormUrlEncodedContent(fields);
        var response = await client.PostAsync($"{PageUrl}?handler={handler}", content, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, html);
        return html;
    }

    private sealed class AdminAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public new const string Scheme = "OffHoursAccessTestAdmin";

        // Adds the IT Operations role to a request
        public const string OperationsHeader = "X-Test-Operations";

        // Keycloak roles use this claim type, which dynamic claims do not overwrite
        private const string RoleClaimType = "client_roles";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
                [
                    new Claim(AbpClaimTypes.UserId, "3f0c1c0e-7f7b-4f0e-9a55-0f7f4f4a1d11"),
                    new Claim(AbpClaimTypes.UserName, "test-admin"),
                    new Claim(RoleClaimType, IdentityConsts.ITAdminRoleName)
                ],
                Scheme, AbpClaimTypes.UserName, RoleClaimType);
            if (Request.Headers.ContainsKey(OperationsHeader))
            {
                identity.AddClaim(new Claim(RoleClaimType, IdentityConsts.ITOperationsRoleName));
            }

            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme)));
        }
    }
}
