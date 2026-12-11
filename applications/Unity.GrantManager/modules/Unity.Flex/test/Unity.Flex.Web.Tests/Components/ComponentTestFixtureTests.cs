using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Unity.GrantManager;

namespace Unity.Flex.Web.Tests.Components;

[Collection(ComponentTestCollection.Name)]
public class ComponentTestFixtureTests
{
    private readonly ComponentTestFixture _fixture;

    public ComponentTestFixtureTests(ComponentTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Host_StartsInDevelopment_WithWebContentRoot()
    {
        await using var developmentFixture = _fixture.WithWebHostBuilder(builder =>
            builder.UseEnvironment(Environments.Development));

        var environment = developmentFixture.Services.GetRequiredService<IWebHostEnvironment>();

        environment.IsDevelopment().ShouldBeTrue();
        environment.ContentRootPath.ShouldBe(WebContentDirectoryFinder.CalculateContentRootFolder());
    }
}
