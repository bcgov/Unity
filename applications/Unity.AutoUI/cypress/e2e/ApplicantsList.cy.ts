/// <reference types="cypress" />

import { loginIfNeeded } from "../support/auth";
import { NavigationPage } from "../pages/NavigationPage";

describe("Applicants list", { retries: 0 }, () => {
  const navigation = new NavigationPage();
  const table = "#ApplicantsTable";
  const rows = `${table} tbody tr`;
  const checkboxes = `${rows} .checkbox-select.chkbox`;

  function clearSelectedRows(remaining: number): void {
    if (remaining === 0) return;
    cy.get("body").then(($body) => {
      if ($body.find(`${checkboxes}:checked`).length > 0) {
        cy.get(`${checkboxes}:checked`).first().uncheck({ force: true });
        clearSelectedRows(remaining - 1);
      }
    });
  }

  const columnLabels = [
    "Applicant Name", "Applicant ID", "Organization Name", "Organization Number",
    "Organization Status", "Organization Type", "Status", "Red-Stop",
    "Non-Registered Business Name", "Non-Registered Organization Name", "Sector",
    "SubSector", "Approx. Number of Employees", "Indigenous",
    "Other Sector/Sub/Industry Description", "FYE Month", "Business Number",
    "FYE Day", "Fiscal Year End", "Started Operating Date", "Is Duplicated",
    "Created Date", "Last Modified",
  ];

  beforeEach(() => {
    loginIfNeeded({ timeout: 60000 });
    if (["uat", "prod"].includes(String(Cypress.expose("environment")).toLowerCase())) {
      cy.get(".unity-user-initials").click();
      cy.get("#user-dropdown .btn-dropdown span").invoke("text").then((tenant) => {
        cy.get("body").click(0, 0);
        if (tenant.trim() !== "Default Grants Program") {
          navigation.switchToDefaultGrantsProgramIfAvailable();
        }
        navigation.verifyCurrentTenant("Default Grants Program");
        cy.get("body").click(0, 0);
      });
    }
    cy.visit(`${Cypress.expose("webapp.url")}GrantApplicants`, {
      onBeforeLoad(win) {
        win.localStorage.removeItem("DataTables_ApplicantsTable");
        win.localStorage.removeItem("Applicants_RequestedFields");
      },
    });
    cy.location("pathname").should("eq", "/GrantApplicants");
    cy.get(checkboxes, { timeout: 30000 }).should("have.length.at.least", 2);
  });

  it("shows and toggles every applicants column", () => {
    cy.contains("#dynamicButtonContainerId button", "Columns").should("be.visible").click();
    cy.get(".dt-button-collection a.dropdown-item", { timeout: 20000 }).should(
      "have.length", columnLabels.length,
    );
    columnLabels.forEach((label) => {
      const exactLabel = new RegExp(`^${Cypress._.escapeRegExp(label)}$`);
      cy.contains(".dt-button-collection a.dropdown-item", exactLabel)
        .should("exist")
        .then(($option) => {
          cy.window().then((win) => {
            const dt = (win as any).jQuery(table).DataTable();
            const index = dt.columns().header().toArray().findIndex(
              (header: HTMLElement) => header.textContent?.trim() === label,
            );
            expect(index, `${label} column index`).to.be.greaterThan(-1);
            const column = () => dt.column(index);
            const wasVisible = column().visible();
            cy.wrap($option).click({ force: true });
            cy.window().should(() => {
              expect(column().visible(), `${label} toggled`).to.eq(!wasVisible);
            });
            cy.contains(".dt-button-collection a.dropdown-item", exactLabel).click({ force: true });
            cy.window().should(() => {
              expect(column().visible(), `${label} restored`).to.eq(wasVisible);
            });
          });
        });
    });
  });

  it("updates action buttons for zero, one, two, and three selected applicants", () => {
    const unavailable = "action-bar-btn-unavailable";
    cy.get("#openApplicant, #deleteApplicant, #unmergeApplicants").each(($button) => {
      cy.wrap($button).should("have.class", unavailable);
    });
    cy.get("#mergeApplicants").should("have.class", "d-none");
    cy.get("#btn-toggle-filter").should("be.visible");
    cy.contains("#dynamicButtonContainerId button", "Export").should("be.visible");
    cy.get("button.grp-savedStates").should("be.visible");

    cy.get(checkboxes).first().check({ force: true });
    cy.get("#openApplicant, #deleteApplicant, #unmergeApplicants").each(($button) => {
      cy.wrap($button).should("not.have.class", unavailable);
    });
    cy.get("#mergeApplicants").should("have.class", "d-none");

    cy.get(checkboxes).eq(1).check({ force: true });
    cy.get("#openApplicant, #deleteApplicant, #unmergeApplicants").each(($button) => {
      cy.wrap($button).should("have.class", unavailable);
    });
    cy.get("#mergeApplicants").should("not.have.class", "d-none");

    cy.get(checkboxes).then(($boxes) => {
      if ($boxes.length > 2) {
        cy.get(checkboxes).eq(2).check({ force: true });
        cy.get("#mergeApplicants").should("have.class", "d-none");
      }
    });

    clearSelectedRows(3);
    cy.get(`${checkboxes}:checked`).should("not.exist");
    cy.window().should((win) => {
      const selected = (win as any).jQuery(table).DataTable().rows({ selected: true }).count();
      expect(selected, "selected applicant rows").to.eq(0);
    });
    cy.get("#openApplicant").should("have.class", unavailable);
    cy.get("#mergeApplicants").should("have.class", "d-none");
  });

  it("opens the selected applicant from the list", () => {
    cy.get(checkboxes).first().check({ force: true });
    cy.get("#openApplicant").should("not.have.class", "action-bar-btn-unavailable")
      .and("be.visible").click();
    cy.location("pathname").should("eq", "/GrantApplicants/Details");
    cy.location("search").should("match", /ApplicantId=[0-9a-f-]{36}/i);
  });

  it("opens the merge preview for two applicants without submitting it", () => {
    cy.get(checkboxes).first().check({ force: true });
    cy.get(checkboxes).eq(1).check({ force: true });
    cy.get("#mergeApplicants").should("be.visible").click();
    cy.get("#applicantListMergeModal.show").should("be.visible");
  });

  it("opens the filter and saved-view controls without changing applicant data", () => {
    cy.get("#btn-toggle-filter").click();
    cy.get("#showFilter").should("be.visible").check();
    cy.get("#showFilter").should("be.checked");
    cy.get(".tr-toggle-filter").should("exist");
    cy.get("#btn-toggle-filter").click();
    cy.get("button.grp-savedStates").click();
    cy.contains("a.dropdown-item", "Reset to Default View").should("be.visible");
  });

  it("filters by an applicant shown in the current environment", () => {
    cy.get(rows).then(($initialRows) => {
      const initialCount = $initialRows.length;
      const noMatch = `cypress-no-applicant-${Date.now()}`;
      expect($initialRows.text(), "no-match query absent from displayed applicants").not.to.include(noMatch);
      cy.get(`${rows} a[href^="/GrantApplicants/Details?ApplicantId="]`)
        .first().invoke("text").then((name) => {
          const searchTerm = name.trim();
          expect(searchTerm, "applicant name to search").not.to.be.empty;
          cy.get("#search").should("be.visible").clear().type(searchTerm);
          cy.get(rows).should("have.length.at.least", 1);
          cy.get(rows).first().should("contain.text", searchTerm);
          cy.get("#search").clear().type(noMatch);
          cy.window().should((win) => {
            const filtered = (win as any).jQuery(table).DataTable().rows({ search: "applied" }).count();
            expect(filtered, "no applicants match the search").to.eq(0);
          });
          cy.get(`${rows} .dt-empty`).should("exist");
          cy.get("#search").clear();
          cy.get(rows).should("have.length", initialCount);
        });
    });
  });

  it("changes the page length and uses pagination when more than one page exists", () => {
    cy.get(".dt-length select").should("be.visible").then(($select) => {
      const options = Array.from(($select[0] as HTMLSelectElement).options, (option) => option.value);
      expect(options, "available page lengths").to.include("25");
      cy.wrap($select).select("25");
    });
    cy.get(".dt-length select").should("have.value", "25");
    cy.get(".dt-info").should("be.visible");
    cy.get(".dt-paging").should("be.visible");
    cy.window().then((win) => {
      const page = () => (win as any).jQuery(table).DataTable().page.info().page;
      const startingPage = page();
      cy.get(".dt-paging .next").then(($next) => {
        if ($next.is(":disabled") || $next.hasClass("disabled")) {
          cy.wrap($next).should("be.disabled");
        } else {
          cy.wrap($next).click();
          cy.window().should(() => expect(page()).to.eq(startingPage + 1));
          cy.get(".dt-paging .previous").click();
          cy.window().should(() => expect(page()).to.eq(startingPage));
        }
      });
    });
  });
});
