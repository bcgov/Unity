using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unity.GrantManager.EntityFrameworkCore;

#nullable disable

namespace Unity.GrantManager.Migrations.HostMigrations;

[DbContext(typeof(GrantManagerDbContext))]
[Migration("20261201230000_RenameContact2Permission")]
public partial class RenameContact2Permission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM "PermissionGrants" old_grant
            WHERE old_grant."Name" = 'GrantApplicationManagement.ApplicantInfo.SigningAuthority.Update'
              AND EXISTS (
                  SELECT 1 FROM "PermissionGrants" new_grant
                  WHERE new_grant."Name" = 'GrantApplicationManagement.ApplicantInfo.Contact2.Update'
                    AND new_grant."TenantId" IS NOT DISTINCT FROM old_grant."TenantId"
                    AND new_grant."ProviderName" = old_grant."ProviderName"
                    AND new_grant."ProviderKey" = old_grant."ProviderKey"
              );

            UPDATE "PermissionGrants"
            SET "Name" = 'GrantApplicationManagement.ApplicantInfo.Contact2.Update'
            WHERE "Name" = 'GrantApplicationManagement.ApplicantInfo.SigningAuthority.Update';

            DELETE FROM "ResourcePermissionGrants" old_grant
            WHERE old_grant."Name" = 'GrantApplicationManagement.ApplicantInfo.SigningAuthority.Update'
              AND EXISTS (
                  SELECT 1 FROM "ResourcePermissionGrants" new_grant
                  WHERE new_grant."Name" = 'GrantApplicationManagement.ApplicantInfo.Contact2.Update'
                    AND new_grant."TenantId" IS NOT DISTINCT FROM old_grant."TenantId"
                    AND new_grant."ProviderName" = old_grant."ProviderName"
                    AND new_grant."ProviderKey" = old_grant."ProviderKey"
                    AND new_grant."ResourceName" = old_grant."ResourceName"
                    AND new_grant."ResourceKey" = old_grant."ResourceKey"
              );

            UPDATE "ResourcePermissionGrants"
            SET "Name" = 'GrantApplicationManagement.ApplicantInfo.Contact2.Update'
            WHERE "Name" = 'GrantApplicationManagement.ApplicantInfo.SigningAuthority.Update';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The migration merges duplicate grants, so their original names cannot be recovered.
    }
}
