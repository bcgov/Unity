# Cypress Test Launcher (Windows)

`CypressTestLauncher.bat` opens a dialog to run the Unity AutoUI tests in GUI or Headless mode against DEV, DEV2, TEST, UAT, or PROD.

## Prerequisites

- Windows with PowerShell and Node.js on PATH.
- Cypress dependencies installed in `applications/Unity.AutoUI` (`npm ci`).
- Local credentials under `cypress/config/`. See [config setup](cypress/config/README-gitignore-config-json-files.md).

Copy `cypress/config/unity-cypress-config.json.example` to `cypress/config/unity-cypress-config.json` and fill in the `CYPRESS_CONFIG_<ENV>` blocks for the environments you use. This combined file is preferred. If it does not exist, the launcher uses the selected environment's `cypress/config/<env>.json` (such as `dev.json`), created from the matching `.example` file. Do not commit credentials.

When the combined file exists, it must contain a valid block for the selected environment; the individual file is not used as a fallback for a missing block.

## Run

Double-click `CypressTestLauncher.bat` in `applications/Unity.AutoUI`, select an environment and either GUI or Headless, then click **Launch Cypress**. The batch file changes to its own directory, so no local path edits are required.

The launcher sets `UNITY_CYPRESS_ENV` to the selected environment and starts `scripts/run-cypress.js` in a new PowerShell window. GUI runs `open --browser chrome`; Headless runs `run --browser chrome`. Cypress loads the matching local config; the launcher does not copy or overwrite any config files.

The launcher uses `-ExecutionPolicy Bypass` and `-NoExit` so the new window remains open for logs.
