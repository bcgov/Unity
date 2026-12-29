/// <reference types="cypress" />

import { loginIfNeeded } from "../support/auth";
import { ApplicationsListPage } from "../pages/ApplicationsListPage";

describe("Unity Login and check data from CHEFS", () => {
  const page = new ApplicationsListPage();

  // Column visibility test data - organized by scroll position for maintainability
  const COLUMN_VISIBILITY_DATA = {
    scrollPosition0: [
      "Applicant Name",
      "Category",
      "Submission #",
      "Submission Date",
      "Status",
      "Sub-Status",
      "Community",
      "Requested Amount",
      "Approved Amount",
      "Project Name",
      "Applicant Id",
    ],
    scrollPosition1500: [
      "Tags",
      "Assignee",
      "SubSector",
      "Economic Region",
      "Regional District",
      "Registered Organization Number",
      "Org Book Status",
    ],
    scrollPosition3000: [
      "Project Start Date",
      "Project End Date",
      "Projected Funding Total",
      "Total Paid Amount $",
      "Project Electoral District",
      "Applicant Electoral District",
    ],
    scrollPosition4500: [
      "Community Population",
      "Likelihood of Funding",
      "Total Score",
    ],
    scrollPosition6000: [
      "Assessment Result",
      "Recommended Amount",
      "Due Date",
      "Owner",
      "Decision Date",
      "Project Summary",
      "Organization Type",
      "Business Number",
    ],
    scrollPosition7500: [
      "Due Diligence Status",
      "Decline Rationale",
      "Contact Type",
      "Contact Full Name",
      "Contact Title",
      "Contact Email",
      "Contact Business Phone",
      "Contact Cell Phone",
    ],
    scrollPosition9000: [
      "Contact 2 Type",
      "Contact 2 Name",
      "Contact 2 Title",
      "Contact 2 Email",
      "Contact 2 Business Phone",
      "Contact 2 Cell Phone",
      "Place",
      "Risk Ranking",
      "Notes",
      "Red-Stop",
      "Indigenous",
      "FYE Day",
      "FYE Month",
      "Payout",
      "Unity Application Id",
    ],
  };

  // Columns to toggle during the test - organized for scalability
  const COLUMNS_TO_TOGGLE = {
    // Columns that need single toggle (hidden by default: Available -> Selected)
    singleToggle: [
      "% of Total Project Budget",
      "Applicant Electoral District",
      "Assessment Result",
      "Business Number",
      "Community Population",
      "Contact 2 Business Phone",
      "Contact 2 Cell Phone",
      "Contact 2 Email",
      "Contact 2 Name",
      "Contact 2 Title",
      "Contact 2 Type",
      "Contact Business Phone",
      "Contact Cell Phone",
      "Contact Email",
      "Contact Full Name",
      "Contact Title",
      "Contact Type",
      "Decision Date",
      "Decline Rationale",
      "Due Date",
      "Due Diligence Status",
      "Economic Region",
      "FYE Day",
      "FYE Month",
      "Indigenous",
      "Likelihood of Funding",
      "Non-Registered Organization Name",
      "Notes",
      "Org Book Status",
      "Organization Type",
      "Other Sector/Sub/Industry Description",
      "Owner",
      "Payout",
      "Place",
      "Project Electoral District",
      "Project End Date",
      "Project Start Date",
      "Project Summary",
      "Projected Funding Total",
      "Recommended Amount",
      "Red-Stop",
      "Regional District",
      "Registered Organization Name",
      "Registered Organization Number",
      "Risk Ranking",
      "Sector",
      "SubSector",
      "Total Paid Amount $",
      "Total Project Budget",
      "Total Score",
      "Unity Application Id",
    ],
    // Columns that need double toggle (displayed by default: Selected -> Available -> Selected)
    doubleToggle: [
      "Applicant Id",
      "Applicant Name",
      "Approved Amount",
      "Assignee",
      "Category",
      "Community",
      "Project Name",
      "Requested Amount",
      "Status",
      "Sub-Status",
      "Submission #",
      "Submission Date",
      "Tags",
    ],
  };

  // TEST renders the Submission tab inside an open shadow root (Form.io).
  // Enabling this makes cy.get / cy.contains pierce shadow DOM consistently across envs.
  before(() => {
    Cypress.config("includeShadowDom", true);
  });

  beforeEach(() => {
    loginIfNeeded({ timeout: 60000 });
  });

  it("Switch to Default Grants Program if available", () => {
    page.switchToGrantProgram("Default Grants Program");
  });

  it("Tests the existence and functionality of the Quick Date Range filter", () => {
    // Select "All time" from quick date range dropdown and verify table refreshes
    page
      .selectQuickDateRange("alltime")
      .waitForTableRefresh()
      .verifyQuickDateRangeValue("alltime");
  });

  // With no rows selected verify the visibility of Filter, Export, Save View, and Columns.
  it("Verify the action buttons are visible with no rows selected", () => {
    // Placeholder for future implementation
  });

  // With one row selected verify the visibility of Filter, Export, Save View, and Columns.
  it("Verify the action buttons are visible with one row selected", () => {
    // Placeholder for future implementation
  });

  it("Clicks Payment and force-closes the modal", () => {
    // Ensure table has data and select two rows using page object
    page
      .verifyTableHasData()
      .selectMultipleRows([0, 1])
      .verifyActionBarExists()
      .clickPaymentButtonWithWait()
      .waitForPaymentModalVisible()
      .closePaymentModal()
      .verifyPaymentModalClosed();

    // Verify right-side buttons are still usable
    page
      .verifyDynamicButtonContainerExists()
      .verifyExportButtonVisible()
      .verifySaveViewButtonVisible()
      .verifyColumnsButtonVisible();
  });

  // Walk the Columns dialog and toggle each column on, verifying the column is visible.
  it("Verify all columns in the menu are visible when and toggled on.", () => {
    // Reset to default view and open the Columns dialog
    page.closeOpenDropdowns().resetToDefaultView().openColumnsMenu();

    // Toggle all single-toggle columns (off by default, turn on)
    page.toggleColumns(COLUMNS_TO_TOGGLE.singleToggle);

    // Toggle all double-toggle columns (toggle twice to ensure visibility)
    COLUMNS_TO_TOGGLE.doubleToggle.forEach((column) => {
      page.clickColumnsItem(column).clickColumnsItem(column);
    });

    // Apply the changes
    page.saveColumnsMenu();

    // Verify columns by scrolling through the table horizontally
    page
      .scrollTableHorizontally(0)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition0);

    page
      .scrollTableHorizontally(1500)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition1500);

    page
      .scrollTableHorizontally(3000)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition3000);

    page
      .scrollTableHorizontally(4500)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition4500);

    page
      .scrollTableHorizontally(6000)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition6000);

    page
      .scrollTableHorizontally(7500)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition7500);

    page
      .scrollTableHorizontally(9000)
      .assertVisibleHeadersInclude(COLUMN_VISIBILITY_DATA.scrollPosition9000);
  });

  // Columns dialog: Available is alphabetical, preview follows edits, Cancel discards, Save applies order.
  it("Verify the Columns dialog adds, reorders, cancels and saves columns", () => {
    page.closeOpenDropdowns().resetToDefaultView().openColumnsMenu();

    // Available (hidden) columns are listed alphabetically
    page.getAvailableColumns().then((available) => {
      const sorted = [...available].sort((a, b) =>
        a.toLowerCase().localeCompare(b.toLowerCase()),
      );
      expect(available, "Available list is alphabetical").to.deep.equal(sorted);
    });

    // Add a column with the > button: it goes to the end of Selected and into the preview
    page.selectColumnsItem("Business Number").clickColumnsButton("add");
    page.getSelectedColumns().then((selected) => {
      expect(selected[selected.length - 1]).to.equal("Business Number");
    });
    page.getColumnsPreview().then((preview) => {
      expect(preview[preview.length - 1]).to.equal("Business Number");
    });

    // Move it up one place with the up button; the preview follows
    page.clickColumnsButton("up");
    page.getSelectedColumns().then((selected) => {
      expect(selected[selected.length - 2]).to.equal("Business Number");
    });

    // Cancel discards everything: the table does not show the column
    page.cancelColumnsMenu();
    page.getVisibleHeaderTitles().then((titles) => {
      expect(titles, "Cancel leaves the table unchanged").not.to.include("Business Number");
    });

    // Add it again, move it to the top, and Save: the table shows it first
    page.openColumnsMenu().selectColumnsItem("Business Number").clickColumnsButton("add");
    page.getSelectedColumns().then((selected) => {
      Cypress._.times(selected.length - 1, () => page.clickColumnsButton("up"));
    });
    page.getColumnsPreview().then((preview) => {
      expect(preview[0]).to.equal("Business Number");
    });
    page.saveColumnsMenu();
    page.getVisibleHeaderTitles().then((titles) => {
      expect(titles[0], "Saved order is applied to the table").to.equal("Business Number");
    });

    // Remove it with the < button and Save: the table no longer shows it
    page.openColumnsMenu().selectColumnsItem("Business Number").clickColumnsButton("remove");
    page.saveColumnsMenu();
    page.getVisibleHeaderTitles().then((titles) => {
      expect(titles).not.to.include("Business Number");
    });

    // Leave the list in its default state for later specs
    page.resetToDefaultView();
  });

  it("Verify Logout", () => {
    cy.logout();
  });
});
