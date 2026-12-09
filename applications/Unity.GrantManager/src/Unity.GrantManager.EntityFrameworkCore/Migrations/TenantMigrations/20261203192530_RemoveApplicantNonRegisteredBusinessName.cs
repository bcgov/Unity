using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unity.GrantManager.Migrations.TenantMigrations
{
    /// <inheritdoc />
    public partial class RemoveApplicantNonRegisteredBusinessName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve legacy values: copy NonRegisteredBusinessName into NonRegOrgName
            // only where NonRegOrgName is empty and the legacy value is not.
            migrationBuilder.Sql(@"
                UPDATE ""Applicants""
                SET ""NonRegOrgName"" = ""NonRegisteredBusinessName""
                WHERE (""NonRegOrgName"" IS NULL OR btrim(""NonRegOrgName"") = '')
                  AND ""NonRegisteredBusinessName"" IS NOT NULL
                  AND btrim(""NonRegisteredBusinessName"") <> '';");

            migrationBuilder.DropColumn(
                name: "NonRegisteredBusinessName",
                table: "Applicants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Values copied into NonRegOrgName in Up are not moved back: they cannot be
            // distinguished from values that were already there.
            migrationBuilder.AddColumn<string>(
                name: "NonRegisteredBusinessName",
                table: "Applicants",
                type: "text",
                nullable: true);
        }
    }
}
