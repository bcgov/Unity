using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Unity.Modules.Shared.Http;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Xunit;

namespace Unity.GrantManager.Integrations.Css;

public class CssApiServiceLoggingTests
{
    [Theory]
    [InlineData(false, HttpStatusCode.BadRequest, "PRIVATE_RESPONSE_BODY")]
    [InlineData(false, HttpStatusCode.OK, "{\"PRIVATE_RESPONSE_BODY\":")]
    [InlineData(true, HttpStatusCode.BadRequest, "PRIVATE_RESPONSE_BODY")]
    [InlineData(true, HttpStatusCode.OK, "{\"PRIVATE_RESPONSE_BODY\":")]
    public async Task SearchFailures_DoNotLogResponseBodiesOrSearchTerms(bool tokenFailure, HttpStatusCode status, string body)
    {
        var endpointService = Substitute.For<IEndpointManagementAppService>();
        endpointService.GetUgmUrlByKeyNameAsync(Arg.Any<string>()).Returns("https://css.example.test");
        var tokenCache = Substitute.For<IDistributedCache<TokenValidationResponse, string>>();
        TokenValidationResponse? cachedToken = tokenFailure ? null : new TokenValidationResponse
        {
            AccessToken = "test-token",
            ExpiresIn = 3600
        };
        tokenCache.GetAsync("CssApiKey", token: Arg.Any<CancellationToken>()).Returns(Task.FromResult(cachedToken));
        using var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        using var tokenClient = new HttpClient(new ResponseHandler(response));
        var clientFactory = Substitute.For<IHttpClientFactory>();
        clientFactory.CreateClient(Arg.Any<string>()).Returns(tokenClient);
        var http = Substitute.For<IResilientHttpRequest>();
        http.HttpAsync(HttpMethod.Get, Arg.Any<string>(), null, "test-token",
            cancellationToken: Arg.Any<CancellationToken>()).Returns(response);
        var logger = Substitute.For<ILogger>();
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger(Arg.Any<string>()).Returns(logger);
        using var services = new ServiceCollection()
            .AddSingleton(loggerFactory)
            .BuildServiceProvider();
        var service = new CssApiService(endpointService, http, clientFactory,
            tokenCache, Options.Create(new CssApiOptions { Env = "test" }))
        {
            LazyServiceProvider = new AbpLazyServiceProvider(services)
        };

        var result = await service.SearchUsersAsync("bceid", "PrivateGivenName", "PrivateFamilyName", "private@example.test");

        result.Success.ShouldBeFalse();
        var logs = logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(call => $"{call.GetArguments()[2]} {call.GetArguments()[3]}")
            .ToArray();
        logs.ShouldNotBeEmpty();
        var logText = string.Join("\n", logs);
        logText.ShouldNotContain("PRIVATE_RESPONSE_BODY");
        logText.ShouldNotContain("PrivateGivenName");
        logText.ShouldNotContain("PrivateFamilyName");
        logText.ShouldNotContain("private@example.test");
        logText.ShouldNotContain(Uri.EscapeDataString("private@example.test"));

        var requests = http.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IResilientHttpRequest.HttpAsync)).ToList();
        if (tokenFailure)
        {
            requests.ShouldBeEmpty();
        }
        else
        {
            var url = Assert.IsType<string>(requests.Single().GetArguments()[1]);
            url.ShouldContain("firstName=PrivateGivenName");
            url.ShouldContain("email=" + Uri.EscapeDataString("private@example.test"));
        }
    }

    private sealed class ResponseHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(response);
    }
}
