using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unity.GrantManager.Migrations.TenantMigrations
{
    /// <inheritdoc />
    public partial class ConsolidateApplicationContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContactWorkPhoneExtension",
                table: "ApplicationContact",
                type: "text",
                nullable: true);

            migrationBuilder.DropIndex(
                name: "IX_ApplicationContact_ApplicationId",
                table: "ApplicationContact");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationContact_ApplicationId_ContactType",
                table: "ApplicationContact",
                columns: new[] { "ApplicationId", "ContactType" });

            migrationBuilder.Sql(
                """
                INSERT INTO "ApplicationContact"
                    ("Id", "ApplicationId", "ContactType", "ContactFullName", "ContactTitle",
                     "ContactEmail", "ContactMobilePhone", "ContactWorkPhone", "ContactWorkPhoneExtension", "TenantId",
                     "ExtraProperties", "ConcurrencyStamp", "CreationTime", "CreatorId",
                     "LastModificationTime", "LastModifierId")
                SELECT gen_random_uuid(), agent."ApplicationId", 'CONTACT_INFORMATION',
                       COALESCE(agent."Name", ''), agent."Title", agent."Email", agent."Phone2",
                       agent."Phone", agent."PhoneExtension", agent."TenantId", agent."ExtraProperties",
                       agent."ConcurrencyStamp", agent."CreationTime", agent."CreatorId",
                       agent."LastModificationTime", agent."LastModifierId"
                FROM "ApplicantAgents" agent
                WHERE agent."ApplicationId" IS NOT NULL
                  AND agent."IsActive"
                  AND NOT EXISTS (
                      SELECT 1
                      FROM "ApplicationContact" existing
                      WHERE existing."ApplicationId" = agent."ApplicationId"
                        AND existing."ContactType" = 'CONTACT_INFORMATION'
                  );

                UPDATE "ApplicationContact" contact
                SET "ContactWorkPhoneExtension" = agent."PhoneExtension"
                FROM "ApplicantAgents" agent
                WHERE agent."IsActive"
                  AND contact."ApplicationId" = agent."ApplicationId"
                  AND contact."TenantId" IS NOT DISTINCT FROM agent."TenantId"
                  AND contact."ContactType" = 'CONTACT_INFORMATION'
                  AND contact."ContactWorkPhoneExtension" IS NULL
                  AND contact."ContactFullName" = COALESCE(agent."Name", '')
                  AND contact."ContactTitle" IS NOT DISTINCT FROM agent."Title"
                  AND contact."ContactEmail" IS NOT DISTINCT FROM agent."Email"
                  AND contact."ContactMobilePhone" IS NOT DISTINCT FROM agent."Phone2"
                  AND contact."ContactWorkPhone" IS NOT DISTINCT FROM agent."Phone";

                WITH matching_roles AS (
                    SELECT link."Id", MIN(agent."RoleForApplicant") AS role
                    FROM "ApplicantAgents" agent
                    JOIN "ContactLinks" link
                      ON link."RelatedEntityType" = 'Applicant'
                     AND link."RelatedEntityId" = agent."ApplicantId"
                     AND link."TenantId" IS NOT DISTINCT FROM agent."TenantId"
                     AND link."IsActive"
                    JOIN "Contacts" person
                      ON person."Id" = link."ContactId"
                     AND person."TenantId" IS NOT DISTINCT FROM agent."TenantId"
                    WHERE agent."IsActive"
                      AND agent."ApplicationId" IS NOT NULL
                      AND NULLIF(TRIM(agent."RoleForApplicant"), '') IS NOT NULL
                      AND NULLIF(TRIM(link."Role"), '') IS NULL
                      AND person."Name" = COALESCE(agent."Name", '')
                      AND person."Title" IS NOT DISTINCT FROM agent."Title"
                      AND person."Email" IS NOT DISTINCT FROM agent."Email"
                      AND person."MobilePhoneNumber" IS NOT DISTINCT FROM agent."Phone2"
                      AND person."WorkPhoneNumber" IS NOT DISTINCT FROM agent."Phone"
                    GROUP BY link."Id"
                    HAVING COUNT(DISTINCT agent."RoleForApplicant") = 1
                )
                UPDATE "ContactLinks" link
                SET "Role" = matching_roles.role
                FROM matching_roles
                WHERE link."Id" = matching_roles."Id";

                INSERT INTO "ApplicationContact"
                    ("Id", "ApplicationId", "ContactType", "ContactFullName", "ContactTitle",
                     "ContactEmail", "ContactMobilePhone", "ContactWorkPhone", "TenantId",
                     "ExtraProperties", "ConcurrencyStamp", "CreationTime", "CreatorId",
                     "LastModificationTime", "LastModifierId")
                SELECT gen_random_uuid(), application."Id", 'CONTACT2',
                       COALESCE(application."SigningAuthorityFullName", ''),
                       application."SigningAuthorityTitle", application."SigningAuthorityEmail",
                       application."SigningAuthorityCellPhone", application."SigningAuthorityBusinessPhone",
                       application."TenantId", application."ExtraProperties",
                       application."ConcurrencyStamp", application."CreationTime", application."CreatorId",
                       application."LastModificationTime", application."LastModifierId"
                FROM "Applications" application
                WHERE (
                        NULLIF(application."SigningAuthorityFullName", '') IS NOT NULL
                     OR NULLIF(application."SigningAuthorityTitle", '') IS NOT NULL
                     OR NULLIF(application."SigningAuthorityEmail", '') IS NOT NULL
                     OR NULLIF(application."SigningAuthorityCellPhone", '') IS NOT NULL
                     OR NULLIF(application."SigningAuthorityBusinessPhone", '') IS NOT NULL
                  )
                  AND NOT EXISTS (
                      SELECT 1
                      FROM "ApplicationContact" existing
                      WHERE existing."ApplicationId" = application."Id"
                        AND existing."ContactType" = 'CONTACT2'
                  );
                """);


            migrationBuilder.Sql(
                """            
                UPDATE "ApplicationFormVersion" t
                SET "SubmissionHeaderMapping" = (
                    SELECT jsonb_object_agg(
                        CASE
                            WHEN key = 'SigningAuthorityFullName'
                                THEN 'Contact2Name'

                            WHEN key = 'Contact2FullName'
                                THEN 'Contact2Name'

                            WHEN key = 'SigningAuthorityTitle'
                                THEN 'Contact2Title'

                            WHEN key = 'SigningAuthorityEmail'
                                THEN 'Contact2Email'

                            WHEN key = 'SigningAuthorityBusinessPhone'
                                THEN 'Contact2Phone'

                            WHEN key = 'SigningAuthorityCellPhone'
                                THEN 'Contact2Phone2'

                            ELSE key
                        END,
                        value ORDER BY CASE
                            WHEN key LIKE 'SigningAuthority%' THEN 0
                            WHEN key = 'Contact2FullName' THEN 1
                            ELSE 2
                        END
                    )
                    FROM jsonb_each(t."SubmissionHeaderMapping"::jsonb)
                )::json
                WHERE t."SubmissionHeaderMapping" IS NOT NULL
                AND jsonb_typeof(t."SubmissionHeaderMapping"::jsonb) = 'object'
                AND t."SubmissionHeaderMapping"::jsonb ?| ARRAY[
                    'SigningAuthorityFullName', 'SigningAuthorityTitle', 'SigningAuthorityEmail',
                    'SigningAuthorityBusinessPhone', 'SigningAuthorityCellPhone', 'Contact2FullName'
                ];

                UPDATE "Notifications"."EmailTemplates"
                SET "BodyHTML" = regexp_replace(
                        regexp_replace(
                            regexp_replace(
                                regexp_replace(
                                    regexp_replace(
                                        regexp_replace("BodyHTML", '\{\{signing_authority_full_name\}\}', '{{contact2_name}}', 'gi'),
                                        '\{\{contact2_full_name\}\}', '{{contact2_name}}', 'gi'),
                                    '\{\{contact_full_name\}\}', '{{contact_name}}', 'gi'),
                                '\{\{signing_authority_title\}\}', '{{contact2_title}}', 'gi'),
                            'Signing Authority Full Name([[:space:]]*=[[:space:]]*\{\{contact2_name\}\})', 'Contact 2 Name\1', 'gi'),
                        'Signing Authority Title([[:space:]]*=[[:space:]]*\{\{contact2_title\}\})', 'Contact 2 Title\1', 'gi'),
                    "ConcurrencyStamp" = gen_random_uuid()::text,
                    "LastModificationTime" = timezone('UTC', now())
                WHERE ("TemplateType" = 'Application' OR "TemplateType" IS NULL OR TRIM("TemplateType") = '')
                  AND (
                      "BodyHTML" ~* '\{\{(signing_authority_(full_name|title)|contact2?_full_name)\}\}'
                      OR "BodyHTML" ~* 'Signing Authority (Full Name[[:space:]]*=[[:space:]]*\{\{contact2_name\}\}|Title[[:space:]]*=[[:space:]]*\{\{contact2_title\}\})'
                  );

                DELETE FROM "Notifications"."TemplateVariables"
                WHERE "Token" IN ('signing_authority_full_name', 'signing_authority_title')
                  AND ("TemplateType" = 'Application' OR "TemplateType" IS NULL OR TRIM("TemplateType") = '');

                UPDATE "Notifications"."TemplateVariables"
                SET "MapTo" = 'contact2Name',
                    "Name" = 'Contact 2 Name'
                WHERE "Token" IN ('contact2_name', 'contact2_full_name')
                  AND ("TemplateType" = 'Application' OR "TemplateType" IS NULL OR TRIM("TemplateType") = '');

                UPDATE "Notifications"."TemplateVariables"
                SET "MapTo" = 'contactName',
                    "Name" = 'Contact Name'
                WHERE "Token" IN ('contact_name', 'contact_full_name')
                  AND ("TemplateType" = 'Application' OR "TemplateType" IS NULL OR TRIM("TemplateType") = '');

                UPDATE "Notifications"."TemplateVariables"
                SET "MapTo" = 'contact2Title',
                    "Name" = 'Contact 2 Title'
                WHERE "Token" = 'contact2_title'
                  AND ("TemplateType" = 'Application' OR "TemplateType" IS NULL OR TRIM("TemplateType") = '');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ContactWorkPhoneExtension", table: "ApplicationContact");

            migrationBuilder.DropIndex(
                name: "IX_ApplicationContact_ApplicationId_ContactType",
                table: "ApplicationContact");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationContact_ApplicationId",
                table: "ApplicationContact",
                column: "ApplicationId");
        }
    }
}
