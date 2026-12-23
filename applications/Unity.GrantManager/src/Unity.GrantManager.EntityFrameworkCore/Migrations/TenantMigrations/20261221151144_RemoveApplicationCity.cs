using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unity.GrantManager.Migrations.TenantMigrations
{
    /// <inheritdoc />
    public partial class RemoveApplicationCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve legacy City values before the column is dropped: copy City into Community
            // wherever Community is empty. Rows that already have a Community keep it.
            migrationBuilder.Sql(@"
                UPDATE ""Applications""
                SET ""Community"" = TRIM(""City"")
                WHERE COALESCE(TRIM(""City""), '') <> ''
                  AND COALESCE(TRIM(""Community""), '') = '';
            ");

            migrationBuilder.DropColumn(
                name: "City",
                table: "Applications");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "Applications",
                type: "text",
                nullable: true);
        }
    }
}
