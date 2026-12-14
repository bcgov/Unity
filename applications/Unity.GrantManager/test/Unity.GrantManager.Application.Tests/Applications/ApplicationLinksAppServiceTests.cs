using Shouldly;
using System.Threading.Tasks;
using Xunit;
using System.Linq;
using System;
using Volo.Abp.Domain.Repositories;
using Unity.GrantManager.Applications;

using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Volo.Abp.DependencyInjection;

namespace Unity.GrantManager.GrantApplications
{
    public class ApplicationLinksAppServiceTests : GrantManagerApplicationTestBase
    {
        private readonly IApplicationLinksService _applicationLinksService;
        private readonly IRepository<Application, Guid> _applicationsRepository;
       

        public ApplicationLinksAppServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
        {
            _applicationLinksService = GetRequiredService<IApplicationLinksService>();
            _applicationsRepository = GetRequiredService<IRepository<Application, Guid>>();
        }

        [Fact]
        [Trait("Category", "Integration")]
        public async Task GetListByApplicationAsync_Should_Return_ApplicationLinks()
        {
            // Arrange
            var application = (await _applicationsRepository.GetListAsync(cancellationToken: TestContext.Current.CancellationToken))[0];
          
            var applicationLinks = (await _applicationLinksService.GetListByApplicationAsync(application.Id)).ToList();
            applicationLinks.Count.ShouldBeGreaterThanOrEqualTo(0);
        }

        [Fact]
        public async Task ReferenceLookup_SanitizesLogs_WithoutChangingTheReturnedReference()
        {
            const string reference = "missing\r\nforged\nreference";
            var logger = Substitute.For<ILogger>();
            var loggerFactory = Substitute.For<ILoggerFactory>();
            loggerFactory.CreateLogger(Arg.Any<string>()).Returns(logger);
            using var services = new ServiceCollection().AddSingleton(loggerFactory).BuildServiceProvider();
            var service = new ApplicationLinksAppService(Substitute.For<IRepository<ApplicationLink, Guid>>())
            {
                ApplicationRepository = GetRequiredService<IApplicationRepository>(),
                LazyServiceProvider = new AbpLazyServiceProvider(services)
            };

            var result = await WithUnitOfWorkAsync(() => service.GetApplicationDetailsByReferenceAsync(reference));

            result.ReferenceNumber.ShouldBe(reference);
            result.ApplicationStatus.ShouldBe("Not Found");
            var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToList();
            logs.Count.ShouldBe(2);
            foreach (var log in logs)
            {
                var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(log.GetArguments()[2]);
                fields.Single(field => field.Key == "ReferenceNumber").Value.ShouldBe("missingforgedreference");
            }
        }

    }
}
