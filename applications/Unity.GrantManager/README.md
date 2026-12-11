# Unity Grant Manager Application

This is the main grant management application for the Unity platform. It includes backend services, web components, and database management.

## Subfolders

- `modules/`: Application modules.
- `src/`: Source code for the application.
- `test/`: Test projects and files.

## Getting Started

1. With .NET installed, run `dotnet tool install -g Volo.Abp.Cli` (version 10.7 or newer). If you use the ABP Studio CLI instead, it must be version 3.1.6 or newer. Older ABP CLI versions can't run Yarn 4.
2. **Enable Yarn 4 (once per machine)**: with Node.js 24 installed, run `corepack enable`. The project pins Yarn 4 through the `packageManager` field in `src/Unity.GrantManager.Web/package.json`, and corepack picks it up from there. If `corepack enable` fails with a permissions error on Windows, run `corepack enable --install-directory "%APPDATA%\npm"` instead.
3. **Load JS Dependencies**: Navigate to `.\applications\Unity.GrantManager` and run `abp install-libs` to install JavaScript dependencies. To add or update a JS package, run `yarn` in `src/Unity.GrantManager.Web` (not `npm` or `npx yarn@1`).
4. **Create the Database**: If you are using Visual Studio, right click on the `Unity.GrantManager.DbMigrator` project, select Set as StartUp Project, then hit Ctrl+F5 to run it without debugging. It will create the initial database and seed the initial data.
5. **Run the Web Application**: Right click on the `Unity.GrantManager.Web` project, select Set as StartUp Project and run the application (F5 or Ctrl+F5 in Visual Studio).

### Running Web Tests

Restore JavaScript dependencies with `abp install-libs` before running `Unity.GrantManager.Web.Tests` on a clean checkout. The welcome-page test renders the application's style and script bundles, which require the Git-ignored files under `src/Unity.GrantManager.Web/wwwroot/libs` (including `abp/core/abp.css`). The branch-protection workflows restore these assets only for the web-test matrix job.

The HTTP test host uses real authorization; the shared integrated tests' always-allow services are replaced only in that host. `WebTestFixture` supplies static OpenID Connect discovery configuration so anonymous-request tests can verify login challenges without contacting an identity provider. Both web and Flex component fixtures use the main web project's content root, including when running in Development.

### Running Application Tests

Run `dotnet test test/Unity.GrantManager.Application.Tests/Unity.GrantManager.Application.Tests.csproj` from this folder. CI uses the four-thread conservative parallel profile in `test/Unity.GrantManager.Application.Tests/xunit.runner.ci.json`. Integrated test hosts use a shared no-op logger factory because Quartz stores its logging provider process-wide; disposing one host must not invalidate logging for another. Production logging is unchanged.

### Creating Entity Framework Migrations

1. Update the entity classes and DbContext class
2. In `Unity.GrantManager.EntityFrameworkCore` run `dotnet ef migrations add <Name of your migration script>` in your command line.
    - To remove a newly created migration script, run `dotnet ef migrations remove`.
3. Run the migration scripts by setting `Unity.GrantManager.DbMigrator` and running it.
    - Right click on `Unity.GrantManager.DbMigrator` and click **"Set As Startup Project"**
    - `Ctrl + F5` to run without debugging

## Attachment Preview

Office file preview (DOCX, XLSX, PPTX, ODT, ODS, ODP, RTF, CSV) uses **LibreOffice** for server-side PDF conversion. LibreOffice is installed automatically in the Docker image via the Dockerfile — no manual setup is needed for deployed environments (DEV, TEST, PROD).

**Local development (Visual Studio on Windows):**
LibreOffice conversion requires a Linux environment and is not supported when running the app directly on Windows. Clicking "Preview" on an office file will show the message *"LibreOffice is not installed on the server. File preview is unavailable."* This is expected behaviour. Use the **Download** button to open the file locally. To test the full preview feature, run the application via Docker.

**Preview caching:**
The first preview request converts the file and caches the PDF in S3 alongside the original (e.g. `applications/{id}/preview/{filename}.pdf`). Subsequent preview requests serve the cached PDF. The cached PDF is automatically deleted when the original attachment is deleted.

## See Also

- https://docs.abp.io/en/abp/latest
- https://docs.abp.io/en/abp/latest/Domain-Driven-Design
- https://github.com/abpframework/abp
- https://github.com/abpframework/abp-samples

- [ABP Platform Roadmap](https://docs.abp.io/en/abp/latest/Road-Map)
- [ABP Platform Module Packages](https://abp.io/packages)

- [EF Core Database Migrations](https://docs.abp.io/en/abp/latest/Entity-Framework-Core-Migrations)
