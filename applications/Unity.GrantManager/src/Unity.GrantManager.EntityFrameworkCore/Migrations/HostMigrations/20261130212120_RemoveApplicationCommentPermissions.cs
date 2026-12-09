using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unity.GrantManager.Migrations.HostMigrations
{
    /// <inheritdoc />
    public partial class RemoveApplicationCommentPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The Comments and Add Application Comment permissions no longer exist. Remove every
            // role and user grant of them, in every tenant.
            migrationBuilder.Sql(
                @"DELETE FROM ""PermissionGrants""
                WHERE ""Name"" IN ('GrantApplicationManagement.Comments', 'GrantApplicationManagement.Comments.Add');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversible: the removed grants are not kept anywhere.
        }
    }
}
