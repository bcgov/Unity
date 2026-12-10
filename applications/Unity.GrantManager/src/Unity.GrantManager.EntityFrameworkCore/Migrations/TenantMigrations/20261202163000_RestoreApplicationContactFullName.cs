using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unity.GrantManager.EntityFrameworkCore;

#nullable disable

namespace Unity.GrantManager.Migrations.TenantMigrations;

[DbContext(typeof(GrantTenantDbContext))]
[Migration("20261202163000_RestoreApplicationContactFullName")]
public partial class RestoreApplicationContactFullName : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DO $$
            DECLARE
                old_column_exists boolean;
                new_column_exists boolean;
            BEGIN
                SELECT EXISTS (
                    SELECT 1 FROM pg_attribute
                    WHERE attrelid = to_regclass('"ApplicationContact"')
                      AND attname = 'ContactFullName' AND NOT attisdropped
                ), EXISTS (
                    SELECT 1 FROM pg_attribute
                    WHERE attrelid = to_regclass('"ApplicationContact"')
                      AND attname = 'ContactName' AND NOT attisdropped
                ) INTO old_column_exists, new_column_exists;

                IF new_column_exists AND NOT old_column_exists THEN
                    ALTER TABLE "ApplicationContact" RENAME COLUMN "ContactName" TO "ContactFullName";
                ELSIF new_column_exists OR NOT old_column_exists THEN
                    RAISE EXCEPTION 'Expected exactly one of ApplicationContact.ContactFullName or ContactName';
                END IF;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The original column name may already have existed before this migration.
    }
}
