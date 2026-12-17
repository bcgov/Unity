using Shouldly;
using Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;
using Xunit;

namespace Unity.GrantManager.GrantApplications;

public class ProjectInfoWorksheetBackfillWiringTests(ITestOutputHelper output) : GrantManagerApplicationTestBase(output)
{
    [Fact]
    public void Should_ResolveBackfillAndTenantAuthorizer_When_UsingAppContainer()
    {
        GetRequiredService<ProjectInfoWorksheetBackfillTenantAuthorizer>().ShouldNotBeNull();
        GetRequiredService<IProjectInfoWorksheetBackfillAppService>().ShouldNotBeNull();
    }
}
