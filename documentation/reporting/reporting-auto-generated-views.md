# Auto-Generated Reporting Views (Dynamic) — **Deprecated**

> **Status: deprecated, scheduled for removal.** This path predates the [Reporting Configuration](reporting-configuration.md) system. No new auto views are created: publishing a worksheet or scoresheet, or syncing a CHEFS form version, leaves its report fields empty and creates no view. Views that already exist stay in place and keep receiving data, so existing Metabase reports keep working. Reporting on new form versions, worksheets, and scoresheets is set up through Reporting Configuration. The removal plan is in [Deprecation](#deprecation) below.

## Overview

The Auto (also called *Dynamic*) path produced one PostgreSQL view per **CHEFS form version**, per **published worksheet**, and per **published scoresheet**, with no administrator involvement. Only the definitions that already have a view still use it. It works by:

1. Flattening the source definition into a pipe-delimited list of **report keys** and matching **report columns**, stored on the definition row itself.
2. Flattening each instance's answers into a `ReportData` JSONB snapshot keyed by those report keys.
3. Calling a stored procedure that reads the key/column lists off the definition row and emits a view of `TEXT` columns, each one a lookup into `ReportData`.

Everything is `TEXT` and every column name is derived from the source key. Steps 1 and 3 are no longer reachable from the application: existing definitions keep the keys and columns they were given, and their views are not regenerated. Step 2 still runs, which keeps the existing views current.

```mermaid
flowchart LR
    subgraph DEF["Definition row"]
        K["ReportKeys<br/>(pipe-delimited)"]
        C["ReportColumns<br/>(pipe-delimited)"]
        N["ReportViewName"]
    end
    subgraph INST["Instance row"]
        RD["ReportData (jsonb)<br/>{ key: value }"]
    end
    SAVE["Instance saved"] --> INST
    DEF -.->|"keys and columns fixed<br/>when the view was created"| PROC["Reporting.generate_*_view(id)"]
    PROC -.-> V["Reporting.&quot;Worksheet-name&quot;<br/>all columns TEXT"]
    INST -.->|"read at query time"| V

    style DEF fill:#f9ebea,stroke:#e74c3c
    style INST fill:#f9ebea,stroke:#e74c3c
```

`ReportData` generation on intake and the remaining sync services check the per-tenant `Unity.Reporting` feature (`FeatureConsts.Reporting`).

---

## The three generators

These classes produced the existing views. No application code path calls the fields generators: `ApplicationFormVersionAppService.UpdateOrCreateApplicationFormVersion`, `WorksheetAppService.PublishAsync`, and `ScoresheetAppService.PublishScoresheetAsync` do not invoke them, and no sync service does either. The classes stay in the codebase until [Phase 2](#phase-2--remove-the-data-and-database-objects) deletes them.

| Source | Fields generator | View trigger | Stored procedure |
| --- | --- | --- | --- |
| CHEFS form version | `ReportingFieldsGeneratorService.GenerateAndSetAsync` | ABP background job `SubmissionsDynamicViewGeneratorHandler` (1s delay) | `Reporting.generate_submissions_view(uuid)` |
| Flex worksheet | `WorksheetReportingFieldsGeneratorService.GenerateAndSet` | local event `WorksheetsDynamicViewGeneratorEto` → `WorksheetsDynamicViewGeneratorHandler` | `Reporting.generate_worksheets_view(uuid)` |
| Flex scoresheet | `ScoresheetReportingFieldsGeneratorService.GenerateAndSet` | local event `ScoresheetsDynamicViewGeneratorEto` → `ScoresheetsDynamicViewGeneratorHandler` | `Reporting.generate_scoresheets_view(uuid)` |

### View names

| Source | Pattern | Example |
| --- | --- | --- |
| Form version | `Form-{ApplicationFormName}-V{Version}` | `Form-Community Grants-V3` |
| Worksheet | `Worksheet-{Worksheet.Name}` | `Worksheet-project_budget-v2` |
| Scoresheet | `Scoresheet-{Scoresheet.Name}` | `Scoresheet-standard_review` |

These names are used verbatim as PostgreSQL identifiers. They are mixed-case and contain hyphens and (for forms) spaces — see [Known rough edges](#known-rough-edges).

---

## Persisted state

This is the data that feeds the auto views, and the data that Phase 2 of the deprecation removes. The definition columns are populated only on definitions that have an auto view and are empty on every other form version, worksheet, and scoresheet. The instance column is still written on every intake and save.

### Definition columns — `ReportKeys`, `ReportColumns`, `ReportViewName`

All three are `text NOT NULL`, defined by `Unity.Flex.Reporting.IReportableEntity<T>` for the Flex entities and directly on `ApplicationFormVersion` for CHEFS.

| Table | Schema | Written by |
| --- | --- | --- |
| `ApplicationFormVersion` | `public` | `ReportingFieldsGeneratorService` |
| `Worksheets` | `Flex` | `WorksheetReportingFieldsGeneratorService` |
| `Scoresheets` | `Flex` | `ScoresheetReportingFieldsGeneratorService` |

`ReportKeys` and `ReportColumns` are two parallel `|`-delimited lists (`ReportingConsts.ReportFieldDelimiter = '|'`). The key is the lookup into `ReportData`; the column is the resulting SQL identifier.

- **CHEFS**: keys come from `ApplicationFormVersion.AvailableChefsFields`. Components of type `simplebuttonadvanced`, `datagrid`, and `hidden` are excluded outright; `simplecheckboxes` and `simplecheckboxadvanced` are expanded into one key per option value. Columns are the same keys truncated to `ReportingConsts.ReportColumnMaxLength` (63).
- **Worksheets / scoresheets**: keys and columns are produced per field by `ReportingFieldsGeneratorFactory` — `CheckboxGroupReportingFieldsGenerator` and `DataGridReportingFieldsGenerator` expand into multiple keys, everything else via `DefaultReportingFieldsGenerator` / `DefaultFieldsGenerator`.

### Instance columns — `ReportData`

All three are `jsonb NOT NULL DEFAULT '{}'`.

| Table | Schema | Written by |
| --- | --- | --- |
| `ApplicationFormSubmissions` | `public` | `GenerateReportDataHandler` on `ApplicationProcessEvent` (intake) |
| `WorksheetInstances` | `Flex` | `WorksheetsManager` on instance save → `WorksheetsReportingDataGeneratorService` |
| `ScoresheetInstances` | `Flex` | `ScoresheetsManager` on answer save → `ScoresheetsReportingDataGeneratorService` |

The generators seed the dictionary with every report key mapped to `null`, then overwrite the ones that have values, so the JSON shape is stable across instances. `ScoresheetsReportingDataGeneratorService` additionally writes a `TotalScore` entry. Both Flex generators swallow all exceptions and log — reporting data never blocks intake or assessment.

---

## The stored procedures

`generate_submissions_view`, `generate_worksheets_view`, and `generate_scoresheets_view` are effectively the same 58-line procedure three times over, differing only in the definition table, the instance table, and the passthrough columns.

```sql
CREATE OR REPLACE PROCEDURE "Reporting".generate_worksheets_view(IN table_a_id uuid)
...
    SELECT "ReportViewName", "ReportColumns", "ReportKeys" INTO view_name, view_columns, view_keys
    FROM "Flex"."Worksheets" WHERE "Id" = table_a_id;

    column_names := string_to_array(view_columns, '|');
    key_names    := string_to_array(view_keys, '|');
    ...
    -- one clause per key
    select_clause := ... format(
        'COALESCE((SELECT value::TEXT FROM jsonb_each_text("ReportData") WHERE key = %L LIMIT 1), '''') AS %I',
        key_names[i], column_names[i]);

    EXECUTE format('DROP VIEW IF EXISTS %I', view_name);
    EXECUTE format('CREATE VIEW "Reporting".%I AS SELECT ... %s FROM (...) AS subquery', view_name, select_clause, table_a_id);
```

Passthrough columns per procedure:

| Procedure | Definition table | Instance table | Passthrough columns |
| --- | --- | --- | --- |
| `generate_submissions_view` | `public.ApplicationFormVersion` | `public.ApplicationFormSubmissions` (filtered on `ApplicationFormVersionId`) | `Id`, `ApplicationId` |
| `generate_worksheets_view` | `Flex.Worksheets` | `Flex.WorksheetInstances` (filtered on `WorksheetId`) | `Id`, `CorrelationId`, `CorrelationProvider` |
| `generate_scoresheets_view` | `Flex.Scoresheets` | `Flex.ScoresheetInstances` (filtered on `ScoresheetId`) | `Id`, `CorrelationId`, `CorrelationProvider`, `TotalScore` |

`TotalScore` is the only non-`TEXT` column any of the three produces: `COALESCE(("ReportData"->>'TotalScore')::integer, 0)`.

There is a `column_definitions` variable built in all three procedures that is never used — dead code carried through every copy.

---

## Maintenance / ops tooling

Three IT-Admin-only application services exist to backfill `ReportData` drift. None have a UI; they are reachable through ABP's auto-generated API. Each takes an optional `tenantId` and otherwise loops every tenant, checking the `Unity.Reporting` feature per tenant. None of them generates report fields or views.

| Service | Method | What it backfills |
| --- | --- | --- |
| `FormsReportSyncServiceAppService` | `SyncFormSubmissionData` | Submissions whose `ReportData` is empty or `{}` (batched 25 at a time) |
| `WorksheetReportingFieldsSyncAppService` | `SyncData` | `ReportData` for **all** worksheet instances |
| `ScoresheetReportingFieldsSyncAppService` | `SyncAnswers` | `ReportData` for all scoresheet instances |

All are `[Authorize(IdentityConsts.ITAdminPolicyName)]`.

---

## Known rough edges

These are the reasons the path is being retired, not incidental bugs to fix in place.

1. **Everything is `TEXT`.** Numbers, dates, currency, and booleans all arrive as strings, so every Metabase model on top of an auto view has to cast. The explicit path emits real `NUMERIC` / `DECIMAL(18,2)` / `TIMESTAMP` / `BOOLEAN` columns via the `Reporting.safe_to_*` helpers.
2. **View names are not valid bare identifiers.** `Form-…`, `Worksheet-…`, `Scoresheet-…` all contain a hyphen and are mixed-case. They fail `ReportColumnsMapRepository.IsValidPostgreSqlIdentifier` (`^[a-zA-Z_][a-zA-Z0-9_]*$`), so they must be double-quoted in every query, grant, and Metabase native question that names them. The explicit path's per-view operations cannot address them; only the schema-wide grant in `AssignRoleToAllViewsAsync` covers them.
3. **Unqualified `DROP VIEW`.** `EXECUTE format('DROP VIEW IF EXISTS %I', view_name)` has no schema qualifier, so it resolves against `search_path` while the subsequent `CREATE VIEW` is explicitly `"Reporting".%I`. If `Reporting` is not on the search path the drop silently misses and the create fails on a pre-existing view. The explicit procedures qualify both statements.
4. **Column names are truncated, not de-duplicated.** `ReportingFieldsGeneratorService` truncates each key at 63 characters and does nothing about collisions; two long CHEFS keys sharing a 63-character prefix produce two columns with the same name and the `CREATE VIEW` fails. The explicit path runs a full sanitisation pipeline with numeric-suffix uniquing.
5. **Failures are silent.** All three handlers catch `Exception` and log. Only the submissions handler notifies Teams. There is no `ViewStatus` equivalent and nothing surfaces in the UI, so a tenant can sit with a stale or missing view indefinitely.
6. **Form-version views never refresh.** The `ReportViewName`-empty guard means a re-synced CHEFS schema does not update `ReportKeys`, so newly added form fields never appear in the auto view.
7. **`ReportData` is a second copy of the answers.** It duplicates data that already exists in `Submission`, `WorksheetInstances.CurrentValue`, and `Flex.Answers`, and can drift from them whenever generation fails — which is exactly what the sync services exist to repair.
8. **No cross-version story.** One view per form version means a report that spans versions has to be assembled by hand in Metabase. `formversion_consolidated` / `worksheet_consolidated` in the explicit path exist precisely to solve this.

---

## Deprecation

The removal is phased so that the reporting team can migrate Metabase reports at their own pace. **Phase 1 stops new auto views from appearing and keeps the existing ones fed; Phase 2 removes the existing views, the columns that fed them, and the generation code.** Phase 1 is in place. Phase 2 must not start until the reporting team confirms every Metabase question and model has been re-pointed at an explicitly configured view.

### Prerequisite: the explicit path does not depend on any of this

Verified against the SQL: none of `get_formversion_data`, `get_consolidated_formversion_data`, `get_worksheet_data`, `get_consolidated_worksheet_data`, or `get_scoresheet_data` reads `ReportData`, `ReportKeys`, `ReportColumns`, or `ReportViewName`. They read source data directly:

| Explicit provider | Reads from |
| --- | --- |
| `formversion`, `formversion_consolidated` | `public.ApplicationFormSubmissions."Submission"` |
| `worksheet`, `worksheet_consolidated` | `Flex.WorksheetInstances."CurrentValue"` joined to `Flex.Worksheets` |
| `scoresheet` | `Flex.ScoresheetInstances` → `Assessments` → `Applications`, values from `Flex.Answers` / `Flex.Questions`, total from `Reporting.calculate_scoresheet_total_score` |

So dropping the Auto path's columns cannot break an explicitly configured view.

---

### Phase 1 — stop generating

Goal: no new auto views are created and no new `ReportKeys` / `ReportColumns` / `ReportViewName` values are written. Existing views and columns stay in place, and `ReportData` keeps being generated, so every current Metabase report keeps working and keeps showing new submissions and assessments for the definitions it covers.

What Phase 1 consists of:

- `ApplicationFormVersionAppService.UpdateOrCreateApplicationFormVersion`, `WorksheetAppService.PublishAsync`, and `ScoresheetAppService.PublishScoresheetAsync` do not call the fields generators.
- The sync services have no fields or view backfill; only the `ReportData` methods remain (see [Maintenance / ops tooling](#maintenance--ops-tooling)).
- The `ReportData` path is untouched: `GenerateReportDataHandler`, `WorksheetsManager`, `ScoresheetsManager`, and their data generators. A definition with empty `ReportKeys` produces a `ReportData` value that no view reads.

**What Phase 1 does *not* do:** it does not drop views, columns, or stored procedures, and it does not delete the generator classes. A form version, worksheet, or scoresheet that needs reporting gets a configured view through Reporting Configuration.

**Consequence for existing reports:** an auto view covers one form version, worksheet, or scoresheet. A report built on, for example, `Form-X-V5` keeps working, but submissions to V6 never appear in it; that report moves to a configured view when the program needs V6 data.

**Verification for Phase 1:** publish a worksheet and a scoresheet, and sync a new CHEFS form version, on a tenant with the `Unity.Reporting` feature enabled. Confirm `ReportKeys` / `ReportViewName` stay empty on the new rows and no new views appear in `Reporting` (compare `pg_views` before and after). Then submit against an older form version that has an auto view and confirm the new row appears in it.

---

### Phase 2 — remove the data and database objects

**Precondition (hard gate):** the reporting team confirms in writing that no Metabase model, question, or dashboard — and no external consumer — references any `Form-*`, `Worksheet-*`, or `Scoresheet-*` view. Inventory them per tenant first:

```sql
SELECT schemaname, viewname
FROM pg_views
WHERE schemaname = 'Reporting'
  AND (viewname LIKE 'Form-%' OR viewname LIKE 'Worksheet-%' OR viewname LIKE 'Scoresheet-%');
```

Cross-check that list against the explicitly configured views, which are exactly the `ViewName` values in `Reporting."ReportColumnsMaps"` — anything in `pg_views` under `Reporting` that is *not* in that table is an auto view or an orphan.

**Release 1, code only.** Deploy this before the migration: pods restart one at a time, and old pods still running during the rollout would fail against dropped columns.

| Project | Delete |
| --- | --- |
| `Unity.Flex.Application/Reporting/` | `WorksheetsDynamicViewGeneratorEto.cs`, `WorksheetsDynamicViewGeneratorHandler.cs`, `ScoresheetsDynamicViewGeneratorEto.cs`, `ScoresheetsDynamicViewGeneratorHandler.cs`, `DynamicViewGeneratorEto.cs`, `IReportableEntity.cs`, `ReportingExtensions.cs`, `WorksheetReportingFieldsSyncAppService.cs`, `ScoresheetReportingFieldsSyncAppService.cs` |
| `Unity.Flex.Application/Reporting/FieldGenerators/` | the whole folder |
| `Unity.Flex.Application/Reporting/DataGenerators/` | the whole folder |
| `Unity.Flex.Application.Contracts/Reporting/` | `IWorksheetReportingFieldsSyncAppService.cs`, `IScoresheetReportingFieldsSyncAppService.cs` |
| `Unity.GrantManager.Application/Reporting/` | `SubmissionsDynamicViewGeneratorHandler.cs` (+ `SubmissionsDynamicViewGenerationArgs`), `FieldGenerators/`, `DataGenerators/`, `FormsReportSyncServiceAppService.cs` |
| `Unity.GrantManager.Application.Contracts/Reporting/` | `IFormsReportSyncServiceAppService.cs` |
| `Unity.GrantManager.Application/Intakes/Handlers/` | `GenerateReportDataHandler.cs` |

Also remove the `ReportData` writes from `WorksheetsManager`, `ScoresheetsManager`, and `DataGridWriteService.GenerateReportDataForNewRowAsync` (`Unity.Flex.Web`), and the entity properties listed in steps 3 and 4 below. Keep `ReportingConsts` only if something else still references it.

> **Do not delete the `Reporting/Configuration/` folders.** `Unity.Flex.Application/Reporting/Configuration/` (`WorksheetsMetadataService`, `ScoresheetsMetadataService`, and the two field schema parsers) and `Unity.GrantManager.Application/Reporting/Configuration/` (`FormMetadataService`) belong to the **explicit** path.

`FormScoresheetOperationExecutor` (AI-generated scoresheets) round-trips `ReportColumns`, `ReportKeys`, and `ReportViewName` through the AI payload, and `AIProviderPayloadValidator` requires all three on a scoresheet payload. `AIPromptDataSeeder`'s scoresheet prompt template and `FormScoresheetResponse` carry them too. Strip them from all four together; changing the seeded prompt also needs a data update for tenants with existing prompt rows.

**Release 2, as a single tenant migration:**

1. **Drop the auto views.** Generated names are not predictable from the migration alone, so drop them by pattern in a `DO` block over the `pg_views` list above (`EXECUTE format('DROP VIEW IF EXISTS %I.%I', ...)`).
2. **Drop the stored procedures:**
   ```sql
   DROP PROCEDURE IF EXISTS "Reporting".generate_submissions_view(uuid);
   DROP PROCEDURE IF EXISTS "Reporting".generate_worksheets_view(uuid);
   DROP PROCEDURE IF EXISTS "Reporting".generate_scoresheets_view(uuid);
   ```
   and delete `Scripts/generate_submissions_view.sql`, `Scripts/generate_worksheets_view.sql`, `Scripts/generate_scoresheets_view.sql` along with their `<EmbeddedResource>` entries in `Unity.GrantManager.EntityFrameworkCore.csproj` and their `RunEmbeddedScript` lines in `20260721203242_Initial.cs`.
3. **Drop the definition columns:**
   ```sql
   ALTER TABLE "Flex"."Worksheets"        DROP COLUMN "ReportKeys", DROP COLUMN "ReportColumns", DROP COLUMN "ReportViewName";
   ALTER TABLE "Flex"."Scoresheets"       DROP COLUMN "ReportKeys", DROP COLUMN "ReportColumns", DROP COLUMN "ReportViewName";
   ALTER TABLE public."ApplicationFormVersion" DROP COLUMN "ReportKeys", DROP COLUMN "ReportColumns", DROP COLUMN "ReportViewName";
   ```
   and remove the corresponding properties from `Worksheet`, `Scoresheet`, and `ApplicationFormVersion`.
4. **Drop the instance data columns:**
   ```sql
   ALTER TABLE "Flex"."WorksheetInstances"  DROP COLUMN "ReportData";
   ALTER TABLE "Flex"."ScoresheetInstances" DROP COLUMN "ReportData";
   ALTER TABLE public."ApplicationFormSubmissions" DROP COLUMN "ReportData";
   ```
   and remove the properties (`WorksheetInstance.ReportData` + `SetReportingData`, `ScoresheetInstance.ReportData` + `SetReportingData`, `ApplicationFormSubmission.ReportData`) plus `CreateWorksheetInstanceDto.ReportData` and `WorksheetInstanceReportDto`. `DataGridWriteService.GenerateReportDataForNewRowAsync` in `Unity.Flex.Web` also writes `ReportData` on new data-grid rows and must go with it.

   > `ScoresheetInstances.ReportData` also carries the `TotalScore` entry the auto scoresheet view exposes. The explicit path computes the total independently via `Reporting.calculate_scoresheet_total_score(instance_id)` off `Flex.Answers`, so dropping the column loses no scoring capability — but confirm no other consumer reads `ReportData->>'TotalScore'` before dropping.

5. **Regenerate migrations for both contexts** with the two-context command (`--context GrantTenantDbContext --output-dir Migrations/TenantMigrations`), and take a database backup before running Phase 2 in any environment — `DROP COLUMN` on `ReportData` is irreversible.

**Verification for Phase 2:** after the migration, `SELECT viewname FROM pg_views WHERE schemaname = 'Reporting'` should return exactly the `ViewName` set from `Reporting."ReportColumnsMaps"`.
---

### Sequencing summary

| | Phase 1 | Phase 2 |
| --- | --- | --- |
| Blocked on | Nothing — can ship immediately | Reporting team's Metabase migration complete |
| Removes | Fields-generator call sites and the fields/view sync methods | Generation code, views, procedures, and all six tables' report columns |
| Existing Metabase reports | Keep working and keep receiving data for the versions they cover | Break unless already re-pointed |
| Reversible | Yes (revert the commit) | No (data loss) |
| Tenant migration needed | No | Yes |
