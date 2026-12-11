using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Unity.GrantManager.Applications;
using Unity.Modules.Shared.Http;
using Volo.Abp.Security.Encryption;
using Xunit;

namespace Unity.GrantManager.Integrations.Chefs;

public class FormsApiServiceLoggingTests
{
    [Fact]
    public async Task FormGuid_IsSanitizedForLogging_WithoutChangingCredentials()
    {
        const string formGuid = "form\r\nforged\nentry";
        var endpoints = Substitute.For<IEndpointManagementAppService>();
        endpoints.GetChefsApiBaseUrlAsync().Returns("https://chefs.example.test");
        var encryption = Substitute.For<IStringEncryptionService>();
        encryption.Decrypt("encrypted-key").Returns("original-password");
        var http = Substitute.For<IResilientHttpRequest>();
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        http.HttpAsync(HttpMethod.Get, Arg.Any<string>(),
            basicAuth: Arg.Any<(string, string)?>(),
            cancellationToken: Arg.Any<CancellationToken>()).ReturnsForAnyArgs(response);
        var logger = Substitute.For<ILogger<FormsApiService>>();
        var service = new FormsApiService(endpoints, Substitute.For<IApplicationFormRepository>(),
            encryption, http, logger);

        await service.GetForm(Guid.NewGuid(), formGuid, "encrypted-key");

        var log = logger.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ILogger.Log));
        var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(log.GetArguments()[2]);
        fields.Single(field => field.Key == "FormGuid").Value.ShouldBe("formforgedentry");
        var request = http.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IResilientHttpRequest.HttpAsync));
        var credentials = Assert.IsType<(string username, string password)>(request.GetArguments()[4]);
        credentials.username.ShouldBe(formGuid);
        credentials.password.ShouldBe("original-password");
    }
}
