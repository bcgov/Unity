using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Unity.Payments.PaymentRequests;
using Volo.Abp.Caching;
using Xunit;

namespace Unity.GrantManager.Applications;

public class BulkActionCacheLoggingTests
{
    public enum CacheOperation { Miss, Hit, ReadFailure, Remove, RemoveFailure }

    [Theory]
    [InlineData(false, CacheOperation.Miss)]
    [InlineData(false, CacheOperation.Hit)]
    [InlineData(false, CacheOperation.ReadFailure)]
    [InlineData(false, CacheOperation.Remove)]
    [InlineData(false, CacheOperation.RemoveFailure)]
    [InlineData(true, CacheOperation.Miss)]
    [InlineData(true, CacheOperation.Hit)]
    [InlineData(true, CacheOperation.ReadFailure)]
    [InlineData(true, CacheOperation.Remove)]
    [InlineData(true, CacheOperation.RemoveFailure)]
    public async Task CacheKeys_AreSanitizedOnlyForLogging(bool payments, CacheOperation operation)
    {
        const string key = "valid\r\nforged\nsecond\rline";
        var cache = Substitute.For<IDistributedCache<List<Guid>, string>>();
        var applicationLogger = Substitute.For<ILogger<ApplicationIdsCacheService>>();
        var paymentLogger = Substitute.For<ILogger<PaymentIdsCacheService>>();
        var applicationService = new ApplicationIdsCacheService(cache, applicationLogger);
        var paymentService = new PaymentIdsCacheService(cache, paymentLogger);
        ILogger logger = payments ? paymentLogger : applicationLogger;
        List<Guid>? expected = operation == CacheOperation.Hit ? [Guid.NewGuid()] : null;

        cache.GetAsync(key, token: Arg.Any<CancellationToken>()).Returns(operation == CacheOperation.ReadFailure
            ? Task.FromException<List<Guid>?>(new InvalidOperationException("Cache unavailable"))
            : Task.FromResult(expected));
        cache.RemoveAsync(key, token: Arg.Any<CancellationToken>()).Returns(operation == CacheOperation.RemoveFailure
            ? Task.FromException(new InvalidOperationException("Cache unavailable"))
            : Task.CompletedTask);

        if (operation is CacheOperation.Remove or CacheOperation.RemoveFailure)
        {
            if (payments)
                await paymentService.RemoveAsync(key);
            else
                await applicationService.RemoveAsync(key);

            await cache.Received(1).RemoveAsync(key, token: Arg.Any<CancellationToken>());
        }
        else
        {
            var result = payments
                ? await paymentService.GetPaymentIdsAsync(key)
                : await applicationService.GetApplicationIdsAsync(key);

            result.ShouldBe(expected);
            await cache.Received(1).GetAsync(key, token: Arg.Any<CancellationToken>());
        }

        var entry = logger.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ILogger.Log));
        var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(entry.GetArguments()[2]);
        fields.Single(field => field.Key == "CacheKey").Value.ShouldBe("validforgedsecondline");
        var message = entry.GetArguments()[2]?.ToString();
        message.ShouldNotBeNull();
        message.ShouldNotContain("\r");
        message.ShouldNotContain("\n");
    }
}
