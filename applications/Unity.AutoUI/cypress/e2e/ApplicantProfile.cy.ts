/// <reference types="cypress" />

import { loginIfNeeded } from "../support/auth";
import { NavigationPage } from "../pages/NavigationPage";

describe("Applicant profile in Default Grants Program", { retries: 0 }, () => {
  const program = "Default Grants Program";
  const navigation = new NavigationPage();
  let applicantId: string;

  function openTab(name: string): void {
    cy.get(`#nav-${name}-tab`, { timeout: 20000 }).should("be.visible").click();
    cy.get(`#nav-${name}-tab`).should("have.class", "active");
    cy.get(`#nav-${name}`).should("have.class", "active");
  }

  function typeField(selector: string, value: string): void {
    cy.get(selector).should("be.visible").clear().type(value).then(($input) => {
      if ($input.val() !== value) {
        cy.get(selector).clear().type(value);
      }
      cy.get(selector).should("have.value", value);
    });
  }

  function refreshHistoryGrid(grid: string): void {
    cy.window().then({ timeout: 30000 }, (win) => new Cypress.Promise<void>((resolve) => {
      (win as any).jQuery(`#${grid}Table`).DataTable().ajax.reload(() => resolve());
    }));
  }

  function ensureHistoryRow(
    grid: string,
    field: string,
    marker: string,
    form: string,
    fill: () => void,
  ): void {
    openTab("history");
    cy.get(`#${grid}Table`).should("exist");
    cy.window().should((win) => {
      expect((win as any).jQuery.fn.dataTable.isDataTable(`#${grid}Table`)).to.eq(true);
    });
    refreshHistoryGrid(grid);
    cy.window().then((win) => {
      const table = () => (win as any).jQuery(`#${grid}Table`).DataTable();
      const hasMarker = () => table().rows().data().toArray()
        .some((row: Record<string, unknown>) => row[field] === marker);
      if (hasMarker()) {
        cy.log(`${grid}: today's test row already exists`);
        return;
      }

      const buttons = grid.charAt(0).toLowerCase() + grid.slice(1) + "DynamicButtons";
      cy.intercept("POST", "**/ApplicantHistory/Create*Modal*").as("saveHistoryRow");
      cy.contains(`#${buttons} button`, /^ADD$/).scrollIntoView().should("be.visible").click();
      cy.get(form, { timeout: 20000 }).should("be.visible");
      cy.get(`${form} input[name$=".ApplicantId"]`).should("have.value", applicantId);
      cy.get(`${form} .modal.show`).should("be.visible");
      cy.wait(350);
      fill();
      cy.get(`${form} button[type="submit"]`).should("be.enabled").click();
      cy.wait("@saveHistoryRow").then(({ request, response }) => {
        expect(JSON.stringify(request.body).includes(marker), `${grid} submitted marker`).to.eq(true);
        expect(response?.statusCode, `${grid} save status`).to.eq(204);
      });
      refreshHistoryGrid(grid);
      cy.window().should(() => {
        expect(hasMarker(), `${grid} row saved for chosen applicant`).to.eq(true);
      });
    });
  }

  before(() => {
    loginIfNeeded({ timeout: 60000 });
    cy.get(".unity-user-initials", { timeout: 20000 }).click();
    cy.get("#user-dropdown .btn-dropdown span").invoke("text").then((tenant) => {
      cy.get("body").click(0, 0);
      if (tenant.trim() !== program) navigation.switchToDefaultGrantsProgramIfAvailable();
      cy.get(".unity-user-initials").click();
      cy.get("#user-dropdown .btn-dropdown span").should(($label) => {
        expect($label.text().trim(), "tenant before opening an applicant").to.eq(program);
      });
      cy.get("body").click(0, 0);
    });

    cy.visit(`${Cypress.expose("webapp.url")}GrantApplicants`, {
      onBeforeLoad(win) {
        win.localStorage.removeItem("DataTables_ApplicantsTable");
        win.localStorage.removeItem("Applicants_RequestedFields");
      },
    });
    cy.location("pathname").should("eq", "/GrantApplicants");
    cy.get("#ApplicantsTable tbody tr", { timeout: 30000 })
      .should("have.length.at.least", 2).then(($rows) => {
        const index = Math.floor(Date.now() / 86400000) % $rows.length;
        cy.wrap($rows.eq(index))
          .find('a[href^="/GrantApplicants/Details?ApplicantId="]')
          .first().should("exist").click();
      });
    cy.location("pathname", { timeout: 30000 }).should("eq", "/GrantApplicants/Details");
    cy.location("search").should("match", /ApplicantId=[0-9a-f-]{36}/i);
    cy.get("#DetailsViewApplicantId").invoke("val").then((value) => {
      applicantId = String(value);
      expect(applicantId).to.match(/^[0-9a-f-]{36}$/i);
    });
    cy.get("#main-loading", { timeout: 30000 }).should("not.be.visible");
  });

  it("shows the applicant information", () => {
    openTab("organization-info");
    cy.get("#ApplicantOrganizationInfo_ApplicantId").should("have.value", applicantId);
    cy.get("#ApplicantOrganizationInfoForm").should("be.visible");
    cy.get("#ApplicantOrganizationInfo_ApplicantName").should("exist");
  });

  it("shows the contacts, even if none exist", () => {
    openTab("contacts");
    cy.get(".applicant-contacts-widget").should("be.visible");
    cy.get("#ApplicantContactsTable").should("exist");
    cy.get("#ApplicantContacts_Data").should("exist");
  });

  it("shows the primary physical and mailing addresses", () => {
    openTab("addresses");
    cy.get("#ApplicantAddresses_ApplicantId").should("have.value", applicantId);
    cy.get("#ApplicantAddressesForm").should("be.visible");
    cy.get("#PrimaryPhysicalAddress_Street").should("exist");
    cy.get("#PrimaryMailingAddress_Street").should("exist");
    cy.get("#ApplicantAddressesTable").should("exist");
  });

  it("shows the applicant's submissions", () => {
    openTab("submissions");
    cy.get("#ApplicantSubmissions_ApplicantId").should("have.value", applicantId);
    cy.get("#ApplicantSubmissionsTable").should("exist");
    cy.get("#submissions-search").should("be.visible");
  });

  it("shows the four history grids", () => {
    openTab("history");
    cy.get("#ApplicantHistory_ApplicantId").should("have.value", applicantId);
    ["FundingHistory", "IssueTracking", "AuditHistory", "ReportsHistory"].forEach((grid) => {
      cy.get(`#${grid}Table`).should("exist");
    });
  });

  it("adds a Funding History row when today's test row is missing", () => {
    const marker = `Cypress DGP ${new Date().toISOString().slice(0, 10)} ${applicantId.slice(0, 8)}`;
    ensureHistoryRow("FundingHistory", "grantCategory", marker, "#CreateFundingHistoryForm", () => {
      typeField("#FundingHistoryForm_GrantCategory", marker);
      typeField("#FundingHistoryForm_FundingYear", String(new Date().getUTCFullYear()));
      typeField("#FundingHistoryForm_FundingNotes", "Automated Cypress test record");
      cy.get("#FundingHistoryForm_GrantCategory").should("have.value", marker);
    });
  });

  it("adds an Issue Tracking row when today's test row is missing", () => {
    const marker = `Cypress DGP ${new Date().toISOString().slice(0, 10)} ${applicantId.slice(0, 8)}`;
    ensureHistoryRow("IssueTracking", "issueHeading", marker, "#CreateIssueTrackingForm", () => {
      typeField("#IssueTrackingForm_Year", String(new Date().getUTCFullYear()));
      typeField("#IssueTrackingForm_IssueHeading", marker);
      typeField("#IssueTrackingForm_IssueDescription", "Automated Cypress test record");
      cy.get("#IssueTrackingForm_IssueHeading").should("have.value", marker);
    });
  });

  it("adds an Audit History row when today's test row is missing", () => {
    const marker = `Cypress DGP ${new Date().toISOString().slice(0, 10)} ${applicantId.slice(0, 8)}`;
    ensureHistoryRow("AuditHistory", "auditTrackingNumber", marker, "#CreateAuditHistoryForm", () => {
      typeField("#AuditHistoryForm_AuditTrackingNumber", marker);
      typeField("#AuditHistoryForm_AuditDate", new Date().toISOString().slice(0, 10));
      typeField("#AuditHistoryForm_AuditNote", "Automated Cypress test record");
      cy.get("#AuditHistoryForm_AuditTrackingNumber").should("have.value", marker);
    });
  });

  it("adds a Reports History row when today's test row is missing", () => {
    const marker = `Cypress DGP ${new Date().toISOString().slice(0, 10)} ${applicantId.slice(0, 8)}`;
    ensureHistoryRow("ReportsHistory", "note", marker, "#CreateReportsHistoryForm", () => {
      typeField("#ReportsHistoryForm_FiscalYear", String(new Date().getUTCFullYear()));
      typeField("#ReportsHistoryForm_Note", marker);
      cy.get("#ReportsHistoryForm_FiscalYear").should("have.value", String(new Date().getUTCFullYear()));
    });
  });

  it("shows the applicant's payments", () => {
    openTab("payments");
    cy.get("#ApplicantPaymentsApplicantId").should("have.value", applicantId);
    cy.get("#PaymentsWidget").should("be.visible");
    cy.get("#ApplicantPaymentRequestListTable").should("exist");
  });
});
