using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;
using System.Linq;
using Unity.GrantManager.Applications;
using Unity.GrantManager.EntityFrameworkCore;
using Unity.GrantManager.Migrations.TenantMigrations;
using Xunit;

namespace Unity.GrantManager.Repositories;

public class ApplicationContactMappingTests
{
    [Fact]
    public void ApplicationContactQuery_UsesExistingContactFullNameColumn()
    {
        var options = new DbContextOptionsBuilder<GrantTenantDbContext>()
            .UseNpgsql("Host=localhost;Database=metadata_only;Username=metadata_only")
            .Options;
        using var context = new GrantTenantDbContext(options);

        var sql = context.Set<ApplicationContact>().IgnoreQueryFilters().Select(contact => contact.ContactName).ToQueryString();

        sql.ShouldContain("\"ContactFullName\"");
        sql.ShouldNotContain("\"ContactName\"");
    }

    [Fact]
    public void ContactConsolidationBackfill_UsesExistingContactFullNameColumn()
    {
        var sql = new ConsolidateApplicationContacts().UpOperations.OfType<SqlOperation>().First().Sql;

        sql.ShouldContain("\"ContactFullName\"");
        sql.ShouldNotContain("\"ContactName\"");
    }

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
