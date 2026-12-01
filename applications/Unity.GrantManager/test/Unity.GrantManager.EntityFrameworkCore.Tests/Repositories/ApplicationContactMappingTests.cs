using Microsoft.EntityFrameworkCore;
using Shouldly;
using Unity.GrantManager.EntityFrameworkCore;
using Xunit;

namespace Unity.GrantManager.Repositories;

public class ApplicationContactMappingTests
{
    [Fact]
    public void ApplicationQuery_DoesNotRequireContactTwoColumnsOnApplications()
    {
        var options = new DbContextOptionsBuilder<GrantTenantDbContext>()
            .UseNpgsql("Host=localhost;Database=metadata_only;Username=metadata_only")
            .Options;
        using var context = new GrantTenantDbContext(options);

        var sql = context.Applications.IgnoreQueryFilters().AsNoTracking().ToQueryString();

        sql.ShouldNotContain("\"Contact2FullName\"");
        sql.ShouldNotContain("\"Contact2Email\"");
        sql.ShouldNotContain("\"SigningAuthorityFullName\"");
    }
}
