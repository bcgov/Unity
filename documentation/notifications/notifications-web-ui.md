# Notifications Web UI

The module's own Razor Pages live under `modules/Unity.Notifications/src/Unity.Notifications.Web/Pages/`. Everything an end user does with an *individual* email, however, happens in **host-side** widgets under `src/Unity.GrantManager.Web/` — this module owns the list views and the operations tooling, the host owns the composer.

`NotificationsWebModule` leaves `RazorPagesOptions.Conventions` empty (there is a placeholder `Configure<RazorPagesOptions>` with only a comment), so page authorization here is done with `[Authorize]` attributes on each `PageModel`, not with conventions.

## Module pages

|Page|Purpose|Authorization|
|---|---|---|
|`Notifications/Index.cshtml(.cs)`|**Notification List** — every `EmailLog` in a date window, as a client-side DataTable. Columns: Notification Id (hidden), Submission Id, Applicant Name, Sent Date, Status, From, To, Classification, Subject, Recipient, Email Type. Classification is filtered with the table's per-column filter row like any other column; legacy rows without a stored classification render blank. Toolbar: Open (email detail modal), Filter, Export. Date range is persisted to `localStorage` and rejects future dates.|`[Authorize(NotificationsPermissions.NotificationList.View)]`|
|`NotificationLogs/Index.cshtml(.cs)`|**Notification Logs** — the realtime delivery/diagnostics log. Server-side paged. Filters: free text, notification type, severity, channel, tenant, user, date range. Live-updates over SignalR via the `notificationLogCreated` event.|`[Authorize(IdentityConsts.ITOperationsPermissionName)]`|
|`UnityMessaging/Index.cshtml(.cs)`|**Unity Messaging** — the operator console: who is online across tenants, and the send-to-user / send-to-tenant forms.|`[Authorize(IdentityConsts.ITOperationsPermissionName)]` **and** `[RequiresFeature(NotificationsFeatureConsts.DirectMessaging)]`|
|`NotificationsPageModel`|Shared abstract base — sets `LocalizationResourceType = typeof(NotificationsResource)` and `ObjectMapperContext = typeof(NotificationsWebModule)`.|—|

All three `OnGet` methods are empty; the pages are entirely driven by their `Index.js`.

The Notification List runs **client-side** (`serverSideEnabled` off): `NotificationListAppService.GetListAsync` returns every row in the date window, projected to the list columns only (including `Classification` and its localized `ClassificationText`), and DataTables pages, searches, and sorts in the browser with `deferRender` on. `TotalCount` is the full match count, not a page count. The source comment explains the choice — it mirrors the Applications list, and the 6-month default date window bounds the payload. Only `EmailLog`-backed columns are sortable server-side; `ResolveSorting` allowlists them and silently falls back to `SentDateTime DESC` for anything else, so client input never reaches the dynamic-LINQ ordering raw.

## Menus

Two contributors, both registered in `NotificationsWebModule`.

### `NotificationsMenuContributor` (main menu)

Runs only when the `Unity.Notifications` feature is enabled and the menu is `StandardMenus.Main`:

|Item|Path|Order|Required permission|
|---|---|---|---|
|`Notifications.NotificationList`|`~/Notifications`|9|`Notifications.NotificationList.View`|
|`Notifications.NotificationLogs`|`~/NotificationLogs`|10|`ITOperations`|
|`Notifications.UnityMessaging`|`~/UnityMessaging`|11|`ITOperations`|

The third is added only when `DirectMessaging` is also enabled.

### `NotificationLogsUserMenuContributor` (user dropdown)

Adds a second entry point to Notification Logs at order 90 in `StandardMenus.User`, after checking the `Unity.Notifications` feature **and** explicitly resolving `IPermissionChecker` to confirm `ITOperations`. Note that this contributor gates on the `Unity.Notifications` feature, while the main-menu Notification Logs item does too — so a tenant with `DirectMessaging` on but `Unity.Notifications` off sees no logs menu at all, despite the logs being written by the messaging half.

## Settings tab

`NotificationsSettingPageContributor` adds a `GrantManager.Notifications` group to ABP's Setting Management page (order 2), requiring:

- `SettingManagementFeatures.Enable`
- tenant-side feature `Unity.Notifications`
- permission `NotificationsPermissions.Settings` (`SettingManagement.Notifications`)

`NotificationsSettingViewComponent` renders `Views/Settings/NotificationsSettingGroup/Default.cshtml` with a `NotificationsSettingViewModel`:

|Field|Source|Editable|
|---|---|---|
|`MaximumRetryAttempts`|`EmailMaxRetryAttempts` setting, `TryParse` with fallback `3`, `[MaxValue(10)]`|Yes|
|`EnableEmailDelay`|`EnableEmailDelay` setting|Visible and editable only when `Unity.Notifications.IndividualScheduledNotification` is enabled; its stored value is preserved while hidden.|
|`AllowedFileTypes`|`S3:AllowedFileTypes` configuration|Read-only display|
|`MaxFileSize`|`S3:MaxFileSize`|Read-only display|
|`EmailAttachmentMaxFileSize`|`S3:EmailAttachmentMaxFileSize`|Read-only display|
|`TotalEmailAttachmentMaxFileSize`|`S3:EmailAttachmentsTotalMaxFileSize`, default `"25"`|Read-only display|

Saving goes through `EmailNotificationService.UpdateSettings` (`[Authorize(NotificationsPermissions.Settings)]`), which writes both values with `ISettingManager.SetForCurrentTenantAsync`. The retry value is only written when non-blank.

The tab is much larger than its two settings suggest: `Default.js` (~1500 lines) and `InternalEmailGroups.js` (~945 lines) are the admin UI for **email templates**, **template attachments**, **email address configurations**, and **internal email groups and their members** — all of which are managed from this settings group rather than from dedicated pages.

## Bundles

|Contributor|Adds|
|---|---|
|`NotificationsScriptBundleContributor`|`/libs/select2/dist/js/select2.full.js`, `/libs/signalr/browser/signalr.min.js`|
|`NotificationsStyleBundleContributor`|select2 + select2-bootstrap-5-theme CSS, TinyMCE `oxide` `content.css` and `skin.css`|
|`NotificationsSettingScriptBundleContributor` (nested in the view component)|`Default.js`, `InternalEmailGroups.js`, `select2.full.min.js`|
|`NotificationsSettingStyleBundleContributor`|`Default.css`, select2 CSS|

TinyMCE's skin CSS is bundled here because the template editor on the settings tab is a rich-text field.

Standalone assets not in a bundle: `wwwroot/js/notifications-realtime-client.js` and `wwwroot/css/notifications-realtime-widget.css` (the floating messaging widget), plus each page's own `Index.js`/`Index.css`.

## Host-side surfaces

These are in `src/Unity.GrantManager.Web/`, not in this module, but they are the notification UI most users actually touch.

|Surface|What it does|Gating|
|---|---|---|
|`Views/Shared/Components/EmailsWidget/`|Shared composer for Application and Applicant details, paired with `EmailHistoryWidget`. Application To defaults to `ApplicantAgent.Email`; Applicant To defaults to the primary contact shown in Applicant Contacts. Lists only templates of the matching type. Scheduling requires `Unity.Notifications.IndividualScheduledNotification`, `EnableEmailDelay`, and the applicable Schedule/Send permissions. Disabling the feature removes the scheduling menu and modal, hides the Scheduled Send history column and cancellation controls, and denies scheduling/cancellation APIs. Existing history remains visible.|`Unity.Notifications` feature, `Notifications.Email` to view, `.Send` to compose; Applicant details also requires Applicant access|
|`Views/Shared/Components/Notifications/Default.cshtml`|The form-level **Scheduled & Event Based Notifications** table, with Create/Edit/Cancel actions.|`Notifications.Form.Email.Schedule.Create` for Create/Edit, `.Cancel` for Cancel|
|`Views/Shared/Components/ActionBar/Default.cshtml`|The bulk **Send Email Notification** button and dropdown on the applications list.|`Unity.Notifications` feature **and** `Notifications.Email.Application.SendBulk` **and** the Application email View/Create/Send permissions|
|`Controllers/NotificationsController` (`/Notifications/EmailModal`)|Renders the email detail modal opened from the Notification List, choosing the view from the stored email log: application emails use the `EmailsWidget` (`EmailModal`), applicant emails without an application use `ApplicantEmailModal`, and system emails with neither (FSB-AP payment batches, CAS payment failure summaries) also use `ApplicantEmailModal`, where the `EmailsWidget` renders read-only because there is no owner. Returns `404` for a missing email, another tenant's email, or a mismatched `applicationId`.|`Notifications.NotificationList.View`|
|`Controllers/FormNotificationsApiController` (`api/form-notifications`)|The scheduled-notification configuration API — see [notifications-scheduled-notifications.md](notifications-scheduled-notifications.md#configuration-api).|`Notifications.Form.Tab` family|
|`Pages/ConfigurationManagement/Index.cshtml.cs`|Sets `ShowNotifications` from the `Unity.Notifications` feature check, hiding the notification configuration section when off.|feature only|

### Applicant Email tab

Applicant history selects `EmailLog.ApplicantId` with an empty `ApplicationId`, including existing automatic applicant notifications. It excludes all application-owned messages. The widgets share markup and CSS with Application details and use Applicant-specific history refresh events and counters; printing uses Unity Applicant ID and applicant name.

`POST /api/app/email/initialize-applicant-draft` creates an applicant-owned draft. The existing send/save request accepts `ApplicantId` alongside the existing `ApplicationId`, requiring exactly one owner. `GET /api/form-notifications/templates/{templateId}/applicant-preview?applicantId=...` validates access and template type, then renders the subject/body from applicant fields. HTML substitutions are encoded. External `ApplicationContact` resolves to the displayed primary contact; `SigningAuthority` and `AdditionalContact` resolve matching contacts (by role) from that same list. Internal templates retain distribution-group resolution. Empty resolution leaves To blank for staff to complete.

Backend checks cover owner, tenant, action permissions, draft status, scheduling settings, and template type. Draft template identity is retained in the existing email log's JSON metadata when saving/sending. Existing log columns and delivery infrastructure are reused; no migration or reseeding is required.

## Localization

`Unity.Notifications.Domain.Shared/Localization/Notifications/en.json` holds all 167 keys for both this module's pages and the host-side notification surfaces, under the `NotificationsResource` resource. `NotificationsDomainSharedModule` registers it with `AddVirtualJson("/Localization/Notifications")` and base type `AbpValidationResource`, and maps the `Notifications` exception-code namespace to it — which is what turns `BusinessException(NotificationsErrorCodes.EmailGroupInUse)` into a localizable message. Only codes with the `Notifications:` prefix go through that mapping, and every code the module and the host app throw is a constant in `NotificationsErrorCodes` (`Unity.Notifications.Domain.Shared/NotificationsErrorCodes.cs`).

One key to know about when editing:

- `Setting:Notifications.Mailing.DefaultFromAddress.DisplayName`/`.Description` do not match the key the provider actually requests (`Setting:GrantManager.Notifications.Mailing.DefaultFromAddress.DisplayName`), so the setting renders with its raw key as the label. See [notifications-roadmap.md](notifications-roadmap.md#setting-display-names-dont-resolve).
