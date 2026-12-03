using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unity.GrantManager.EntityFrameworkCore;

#nullable disable

namespace Unity.GrantManager.Migrations.TenantMigrations;

[DbContext(typeof(GrantTenantDbContext))]
[Migration("20261202180000_UnwrapScoresheetQuestionDefinitions")]
public partial class UnwrapScoresheetQuestionDefinitions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DO $$
            DECLARE
                question record;
                definition jsonb;
            BEGIN
                FOR question IN
                    SELECT "Id", "Definition"
                    FROM "Flex"."Questions"
                    WHERE jsonb_typeof("Definition") = 'string'
                LOOP
                    definition := question."Definition";
                    WHILE jsonb_typeof(definition) = 'string' LOOP
                        definition := (definition #>> '{}')::jsonb;
                    END LOOP;

                    IF jsonb_typeof(definition) IS DISTINCT FROM 'object' THEN
                        RAISE EXCEPTION 'Question % definition must be a JSON object', question."Id";
                    END IF;

                    UPDATE "Flex"."Questions"
                    SET "Definition" = definition
                    WHERE "Id" = question."Id";
                END LOOP;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Re-encoding repaired definitions would restore the rendering and scoring bug.
    }
}
