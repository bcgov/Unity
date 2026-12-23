# Flex Web UI

## Admin/config side — building worksheets and scoresheets

`Unity.Flex.Web/Pages/`:

- **`WorksheetConfiguration/Index.cshtml(.cs)`** + modals `UpsertWorksheetModal`, `UpsertSectionModal`, `UpsertCustomFieldModal`, `CloneWorksheetModal`, `PublishWorksheetModal` — the builder UI for defining worksheets → sections → custom fields, including drag/reorder (`ResequenceCustomFieldsAsync`, `ResequenceSectionsAsync`, `MoveToSectionAsync`), cut/copy/paste, undo/redo, JSON export/import and the publish/archive lifecycle. `WorksheetWidget/WorksheetEditor.js` holds the clipboard (`localStorage`, shared between tabs) and the undo history (in memory, per worksheet, lost on refresh).
- **`ScoresheetConfiguration/Index.cshtml(.cs)`** + modals `ScoresheetModal`, `SectionModal`, `QuestionModal`, `CloneScoresheetModal`, `PublishScoresheetModal` — the equivalent builder for scoresheets → sections → questions.
- **`Components/DataGrid/`** (`DataGridReadService`, `DataGridWriteService`, `EditDataRowModal`) — supports the `DataGrid` custom-field type (a repeating-row grid field).

These Razor Pages are hosted **inside** the main app's Configuration Management screen, not as a standalone area: `Unity.GrantManager.Web/Pages/ConfigurationManagement/Index.cshtml` + `ScoresheetConfiguration.js` embed/link to them. `ConfigurationManagement/Index.cshtml.cs` requires the `AnySettingManagementPermission` policy (any permission in the `SettingManagement` permission group, labelled "Tenant Management", see `SettingManagementAccessChecker`) and computes per-section visibility flags — `ShowCustomFields` requires the `"Unity.Flex"` feature and the `Flex.Worksheets` permission, `ShowScoresheets` the feature and `Flex.Scoresheets`.

## Runtime/fill-in side — rendering and capturing instance data

A large library of paired Razor **ViewComponents** under `Views/Shared/Components/`, one pair per field/question type:

- **Definition widgets** — used in the builder to configure a field's constraints.
- **Value widgets** — used to render/capture an instance's value.

Per type: Text, TextArea, Numeric, Currency, Date, DateTime (via a generic `DefaultFieldWidget`), Checkbox, CheckboxGroup, Radio, SelectList, YesNo, DataGrid, BCAddress (BC Address lookup widget) — plus `CustomFieldDefinitionWidget` / `QuestionDefinitionWidget` as type-dispatching wrappers.

**Composite components:**

- `WorksheetWidget` / `WorksheetInstanceWidget` — renders a full worksheet's sections/fields bound to a `WorksheetInstance`, backed by `WorksheetSectionRenderModel` / `WorksheetViewModel` view models.
- `WorksheetListWidget` — lists the worksheets mounted at a given UI anchor.
- `WorksheetConfiguration` / `ScoresheetConfiguration` ViewComponents — embed the builder into a host page.
- `Scoresheet` component (`Scoresheet.js` / `.css`) — the assessor-facing scoring UI.
- `CustomTabWidget` — renders a Flex worksheet as a fully custom application tab (ties back to `FlexConsts.CustomTab`).

## Permissions and feature gating

Flex's permissions gate **building** worksheets and scoresheets, not filling them in. `FlexPermissionDefinitionProvider` adds them to the host's `SettingManagement` permission group (labelled "Tenant Management"): `Flex.Worksheets` ("Worksheet", with child `Flex.Worksheets.Delete`, "Delete") and `Flex.Scoresheets` ("Scoresheet"). `FlexMenus.cs` is an empty stub with no menu items registered.

| Layer | Gate |
|---|---|
| Configuration Management page (builders) | Host policy `AnySettingManagementPermission`: any permission in the `SettingManagement` permission group |
| Custom Fields section within it | ABP tenant feature `"Unity.Flex"` + `Flex.Worksheets` |
| Scoresheets section within it | ABP tenant feature `"Unity.Flex"` + `Flex.Scoresheets` |
| Worksheet configuration: `WorksheetAppService` create/edit/clone/publish/archive/resequence/paste/snapshot/restore/import/export, `WorksheetSectionAppService` and `CustomFieldAppService` mutations, `Pages/WorksheetConfiguration/*` | `[Authorize(FlexPermissions.Worksheets.Default)]`; `WorksheetAppService.DeleteAsync` requires `Flex.Worksheets.Delete` |
| Scoresheet configuration: `ScoresheetAppService` create/update/clone/delete/order/archive/publish/import/export, `SectionAppService` and `QuestionAppService` mutations, `Pages/ScoresheetConfiguration/*` | `[Authorize(FlexPermissions.Scoresheets.Default)]` |
| Runtime use: reading definitions (`Get*`), worksheet instances, custom field values, scoresheet instances | Never the configuration permissions, so users filling in worksheets on the application details page or scoring assessments need neither. `FlexConfigurationPermissionTests` pins both lists. Editing custom field values needs the host permission in the next row |
| Editing custom field values on an application | Host permission `UnitySelector.Custom.SolitaryTab.Update` for a worksheet in its own custom tab, `UnitySelector.Custom.ExistingTab.Update` for one placed inside a built-in tab — chosen from the UI anchor by `CustomFieldPermissions.GetUpdatePermission` (`Unity.GrantManager.Domain.Shared/Flex/`). Without it, `WorksheetInstanceWidget` renders the fields disabled, `CustomTabWidget` hides its Save button and `DataGridWidget` offers no row actions; on the server, `WorksheetInstanceAppService.UpdateAsync`, `EditDataRowModal` and the data grid `DeleteRow` endpoint reject the request (the latter two through `DataGridWriteService.CheckCanEditAsync`), and `PersistWorksheetInstanceValuesHandler` drops the custom field values a built-in tab's save sends along |
| Reporting sync app services (IT tooling) | `[Authorize(IdentityConsts.ITAdminPolicyName)]` |
| Everything else in the Flex module | No explicit `[Authorize]` — relies on the caller (host app service or Razor Page) already having checked the relevant host permission |

A tenant can therefore turn the entire Flex-driven UI off by disabling the `"Unity.Flex"` feature; see [flex-integration.md](flex-integration.md#assessment--scoresheet-scoring) for how the assessment flow falls back to a legacy mechanism in that case.
