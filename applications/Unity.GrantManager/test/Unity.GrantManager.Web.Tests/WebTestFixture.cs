using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Unity.Modules.Shared.MessageBrokers.RabbitMQ.Interfaces;
using Xunit;

namespace Unity.GrantManager;

public class WebTestFixture : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseContentRoot(
            WebContentDirectoryFinder.CalculateContentRootFolder()
            ?? throw new InvalidOperationException("Could not determine the web project content root."));

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
            {
                options.ClientId = "web-tests";
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                    new OpenIdConnectConfiguration
                    {
                        Issuer = "https://identity.example.test",
                        AuthorizationEndpoint = "https://identity.example.test/authorize"
                    });
            });

            var hostedServices = services
                .Where(d => typeof(IHostedService)
                    .IsAssignableFrom(d.ServiceType))
                .ToList();

            foreach (var descriptor in hostedServices)
            {
                if (descriptor.ImplementationType?.Namespace?.Contains("RabbitMQ") == true)
                {
                    services.Remove(descriptor);
                }
            }

if (OperatingSystem.IsWindows())
            {
                services.RemoveAll<Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider>();
            }

            services.Replace(
                ServiceDescriptor.Singleton<IChannelProvider, FakeChannelProvider>()
            );
        });
    }
}

[CollectionDefinition(WebTestCollection.Name)]
public class WebTestCollection : ICollectionFixture<WebTestFixture>
{
    public const string Name = "WebTests";
}
