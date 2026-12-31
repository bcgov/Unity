/// <reference types="cypress" />
// @ts-nocheck

/**
 * Approval Flow Regression Test - Full Approval Workflow
 *
 * This test validates the complete application approval workflow including:
 * - Submission ID resolution (seeded file → static override → dynamic API fetch)
 * - Searching and opening a submission
 * - Review and assessment process
 * - Payment info configuration
 * - Adding comments and attachments
 * - Application approval (confirmed via dialog)
 * - Payment request submission
 * - L1 and L2 payment approvals (two separate users)
 * - Post-approval status and date validation on the Payments table
 */

declare const cy: any;
declare const Cypress: any;
declare const describe: {
  (name: string, callback: () => void): void;
  skip(name: string, callback: () => void): void;
};
declare function it(name: string, callback: (...args: any[]) => void): void;
declare function before(callback: (...args: any[]) => void): void;
declare function beforeEach(callback: (...args: any[]) => void): void;
declare function afterEach(callback: (...args: any[]) => void): void;
declare function require(moduleName: string): any;

const { ApplicationsListPage } = require("../pages/ApplicationsListPage");
const { ApplicationDetailsPage } = require("../pages/ApplicationDetailsPage");
const { ReviewAssessmentPage } = require("../pages/ReviewAssessmentPage");
const { ApplicationDetailsRightTabPage } = require("../pages/ApplicationDetailsRightTabPage");
const { NavigationPage } = require("../pages/NavigationPage");
const { loginIfNeeded } = require("../support/auth");

const isProd =
  (
    Cypress.expose("CHEFS_ENV") ||
    Cypress.expose("environment") ||
    ""
  ).toLowerCase() === "prod";

// ============ Test Configuration ============
const TEST_CONFIG = {
  // Set to null to resolve ID automatically, or provide a value to force a specific submission
  submissionId: null as string | null,
  grantProgram: "Default Grants Program",
  approvedAmount: "5000",
  assignOwner: "Unity User1",
  supplierNumber: Cypress.expose("environment") === "TEST" ? "2002712" : "2009366",
  paymentGroup: "Cheque" as const,
  testComment: "Test comment from automated regression test",
  // Options used when fetching dynamically (ignored when submissionId is set or seeded file exists)
  fetchOptions: {
    categoryFilter: "Data Seeder",
    // Available statuses: 'Submitted', 'Under Assessment', 'Approved', 'Closed', 'Deferred'
    statusFilter: ["Submitted"],
    maxAge: 30, // Only consider submissions created within the last N days
    index: 0, // 0 = latest; increment to avoid collision with concurrent tests
  },
};

const STATUS_ACTIONS = {
  menuButton: "#ApplicationActionDropdown .dropdown-toggle",
  menu: "#ApplicationActionDropdown .dropdown-menu",
  startReview: "#Application_StartReviewButton",
  completeReview: "#Application_CompleteReviewButton",
  startAssessment: "#Application_StartAssessmentButton",
  completeAssessment: "#Application_CompleteAssessmentButton",
  approve: "#Application_ApproveButton",
};

const ADJUDICATION_ACTIONS = {
  completeAssessment: "#AdjudicationTeamLeadActionBar #CompleteButton",
};

const BREADCRUMB_STATUS_SELECTOR =
  ".application-details-breadcrumb .application-status";
const APPLICATIONS_PATH = "GrantApplications";

(isProd ? describe.skip : describe)("Approval Flow Regression Test", () => {
  // Page object instances reused across all tests
  const listPage = new ApplicationsListPage();
  const detailsPage = new ApplicationDetailsPage();
  const reviewPage = new ReviewAssessmentPage();
  const rightTabPage = new ApplicationDetailsRightTabPage();
  const navPage = new NavigationPage();

  // Resolved after "Fetch submission ID from API" — shared across all subsequent tests
  let submissionId: string;
  let failedStep = false;

  // ============ Shared Helpers ============

  /** Navigate to the Payments tab and filter the table by submissionId. */
  function navigateToPaymentsAndSearch(): void {
    listPage.waitForNoBlockingOverlay();
    cy.reload();
    navPage.goToPayments();
    cy.location("pathname", { timeout: 20000 }).should("include", "Payment");
    cy.get("#search", { timeout: 20000 })
      .should("be.visible")
      .clear()
      .type(submissionId);
    cy.contains("tr", submissionId, { timeout: 20000 }).should("exist");
  }

  function navigateToApplicationsList(): void {
    cy.location("pathname", { timeout: 20000 }).then((pathname) => {
      if (pathname !== `/${APPLICATIONS_PATH}`) {
        cy.visit(`${Cypress.expose("webapp.url")}${APPLICATIONS_PATH}`);
      }
    });
    listPage.waitForNoBlockingOverlay();
  }

  /**
   * Seeded submissions can take time to appear in the Grant Applications list.
   * Poll the list with a refresh until the row becomes searchable.
   */
  function waitForSubmissionToAppearInList(
    attempt = 1,
    maxAttempts = 8,
  ): void {
    navigateToApplicationsList();
    dismissBlockingModalIfPresent();

    listPage
      .selectQuickDateRange("last30days")
      .waitForTableRefresh()
      .searchForSubmission(submissionId);

    cy.get("body").then(($body) => {
      const hasRow = $body.find(`tr:contains("${submissionId}")`).length > 0;

      if (hasRow) {
        cy.log(
          `Submission ${submissionId} found in applications list on attempt ${attempt}`,
        );
        return;
      }

      if (attempt >= maxAttempts) {
        throw new Error(
          `Submission ${submissionId} was not visible in the applications list after ${maxAttempts} attempts`,
        );
      }

      cy.log(
        `Submission ${submissionId} not visible yet. Refreshing applications list (attempt ${attempt} of ${maxAttempts})`,
      );
      cy.wait(5000);
      cy.reload();
      waitForSubmissionToAppearInList(attempt + 1, maxAttempts);
    });
  }

  function ensureSiteInfoReady(): void {
    // Reload so the DataTable re-initializes with the SupplierId that was saved
    // in "Configure payment info". Without this reload the DataTable was seeded
    // with an empty SupplierId (from the earlier cy.reload() before save).
    cy.reload();
    listPage.waitForNoBlockingOverlay();

    detailsPage.dismissErrorModalIfPresent();
    detailsPage.goToPaymentInfoTab();
    cy.get("#nav-payment-info-tab").should("have.class", "active");
    detailsPage.dismissErrorModalIfPresent();

    // "Configure payment info" retries once on a known transient CAS token
    // error, but can still occasionally leave SupplierId unset (observed on
    // DEV). With no supplier number the app has nothing to look up and never
    // issues the sites-by-supplier-number request at all, so waiting on that
    // intercept would hang until timeout for no reason — the main test body
    // already skips gracefully when the sites table ends up empty.
    cy.get("#SupplierNumber", { timeout: 20000 })
      .invoke("val")
      .then((value) => {
        if (!value) {
          cy.log("⚠️ SupplierNumber is empty — skipping site list refresh");
          return;
        }

        cy.intercept("GET", "**/api/app/supplier/sites-by-supplier-number**").as("siteRefresh");
        detailsPage.clickRefreshSiteList();
        cy.wait("@siteRefresh");
      });
  }

  function waitForBlockingUiToClear(): void {
    cy.get(".swal2-container", { timeout: 20000 }).should("not.exist");
    cy.get(".modal.show", { timeout: 20000 }).should("not.exist");
    cy.get(".modal-backdrop", { timeout: 20000 }).should("not.exist");
  }

  function openStatusActionsMenu(): void {
    // Dismiss any transient error modal first — waitForBlockingUiToClear() only
    // waits for blocking UI to go away on its own, it never clicks anything, so
    // an error modal that requires a click to close would hang it until timeout.
    detailsPage.dismissErrorModalIfPresent();
    waitForBlockingUiToClear();

    // On DEV the button can re-render (e.g. "Processing..." -> its real label)
    // between assertions, detaching the subject held by a single chained
    // .should().and(). Re-querying fresh for each assertion (per Cypress's
    // own guidance for this error) picks up the current DOM node instead.
    cy.get(STATUS_ACTIONS.menuButton, { timeout: 20000 })
      .filter(":visible")
      .first()
      .scrollIntoView();

    cy.get(STATUS_ACTIONS.menuButton, { timeout: 20000 })
      .filter(":visible")
      .first()
      .should("be.visible")
      .and("not.contain.text", "Processing...")
      .click({ force: true });

    cy.get(STATUS_ACTIONS.menu, { timeout: 20000 }).should("be.visible");
  }

  function clickStatusAction(actionSelector: string): void {
    openStatusActionsMenu();
    cy.get(actionSelector, { timeout: 20000 })
      .filter(":visible")
      .first()
      .should("be.visible")
      .and("not.be.disabled")
      .click({ force: true });
  }

  function clickStatusActionIfEnabled(
    actionSelector: string,
    actionName: string,
  ): void {
    openStatusActionsMenu();
    cy.get("body").then(($body) => {
      const $action = $body.find(actionSelector).filter(":visible");
      if ($action.length === 0) {
        cy.log(`${actionName} not present in dropdown; likely already progressed`);
        cy.get("body").click(0, 0); // close menu
        return;
      }
      if ($action.is(":disabled")) {
        cy.log(`${actionName} is disabled; likely already progressed`);
        cy.get("body").click(0, 0); // close menu
        return;
      }
      cy.wrap($action.first()).click({ force: true });
      confirmStatusActionIfNeeded();
    });
  }

  function confirmStatusActionIfNeeded(): void {
    const confirmIfPresent = ($body: JQuery<HTMLElement>): boolean => {
      if ($body.find(".swal2-popup .swal2-confirm").length > 0) {
        cy.get(".swal2-popup .swal2-confirm", { timeout: 20000 })
          .should("be.visible")
          .click({ force: true });
        cy.get(".swal2-container", { timeout: 20000 }).should("not.exist");
        return true;
      }

      if (
        $body.find(".modal.show .modal-content:contains('Confirm Action')")
          .length > 0
      ) {
        cy.get(".modal.show", { timeout: 20000 })
          .should("be.visible")
          .within(() => {
            cy.contains("button", /^Confirm$/i, { timeout: 20000 })
              .should("be.visible")
              .click({ force: true });
          });
        cy.contains(".modal.show .modal-content", "Confirm Action", {
          timeout: 20000,
        }).should("not.exist");
        cy.get(".modal-backdrop", { timeout: 20000 }).should("not.exist");
        return true;
      }

      return false;
    };

    cy.get("body").then(($body) => {
      if (confirmIfPresent($body)) {
        return;
      }

      cy.wait(750);
      cy.get("body").then(($bodyAfterGracePeriod) => {
        confirmIfPresent($bodyAfterGracePeriod);
      });
    });
  }

  function dismissBlockingModalIfPresent(): void {
    cy.get("body").then(($body) => {
      if ($body.find(".swal2-container .swal2-confirm").length > 0) {
        cy.get(".swal2-container .swal2-confirm", { timeout: 20000 })
          .should("be.visible")
          .click({ force: true });
        cy.get(".swal2-container", { timeout: 20000 }).should("not.exist");
      }

      if ($body.find(".modal.show").length > 0) {
        // Actively close the modal — a leftover from a retry can keep it open indefinitely.
        // Try the modal's own close button first; fall back to Escape so Bootstrap
        // can run its hide animation before we assert the element is gone.
        const $closeBtn = $body.find(
          ".modal.show .btn-close, .modal.show [data-bs-dismiss='modal'], .modal.show button.close",
        );
        if ($closeBtn.length > 0) {
          cy.wrap($closeBtn.first()).click({ force: true });
        } else {
          cy.get("body").type("{esc}", { force: true });
        }
        cy.get(".modal.show", { timeout: 20000 }).should("not.exist");
        cy.get(".modal-backdrop", { timeout: 20000 }).should("not.exist");
      }
    });
  }

  function selectFirstAvailableOptionByLabel(labelText: string): void {
    cy.get("body").then(($body) => {
      if ($body.find(`label:contains('${labelText}'):visible`).length === 0) {
        cy.log(`Label not found (skip): ${labelText}`);
        return;
      }

      cy.contains("label", labelText, { timeout: 10000 })
        .first()
        .then(($label) => {
          const fieldId = ($label.attr("for") || "").trim();
          if (!fieldId) {
            cy.log(`No 'for' attribute on label (skip): ${labelText}`);
            return;
          }

          const selector = `#${fieldId}`;
          if ($body.find(selector).length === 0) {
            cy.log(`Field not found by id (skip): ${selector}`);
            return;
          }

          cy.get(selector, { timeout: 10000 }).then(($select) => {
            const options = $select.find("option").toArray();
            const candidate = options.find((opt) => {
              const value = (opt.getAttribute("value") || "").trim();
              const text = (opt.textContent || "").trim().toLowerCase();
              return value !== "" && text !== "please choose...";
            });

            const value = candidate?.getAttribute("value");
            if (value) {
              cy.wrap($select).select(value, { force: true });
            }
          });
        });
    });
  }

  function populateReviewFieldsRequiredForCompleteReview(): void {
    detailsPage.goToReviewAssessmentTab();

    reviewPage.verifyFormioLoaded();
    cy.get("#ApprovalView_ApprovedAmount", { timeout: 30000 })
      .should("be.visible")
      .and("not.be.disabled");
    reviewPage.enterApprovedAmount(TEST_CONFIG.approvedAmount);

    cy.get("body").then(($body) => {
      if ($body.find("#ApprovalView_FinalDecisionDate").length > 0) {
        reviewPage.setDecisionDateToToday();
      } else {
        cy.log("Decision date field not present yet; skipping date entry");
      }
    });

    selectFirstAvailableOptionByLabel("Likelihood of Funding");
    selectFirstAvailableOptionByLabel("Due Diligence Status");
    selectFirstAvailableOptionByLabel("Assessment Result");
    reviewPage.clickSave();
  }

  function assignSubmissionFromList(ownerName: string): void {
    dismissBlockingModalIfPresent();
    waitForSubmissionToAppearInList();

    listPage.waitForNoBlockingOverlay().selectRowByText(submissionId);

    cy.get("#assignApplication", { timeout: 20000 })
      .should("exist")
      .and("not.have.class", "action-bar-btn-unavailable")
      .and("be.visible")
      .click({ force: true });

    cy.contains(".modal-title", "Assessment Users", { timeout: 20000 }).should(
      "be.visible",
    );

    cy.get("#AssigneeId", { timeout: 20000 })
      .should("be.visible")
      .select(ownerName);

    cy.get("#user-tags-input", { timeout: 20000 })
      .should("be.visible")
      .clear()
      .type(ownerName, { delay: 0 });

    cy.get("body").then(($body) => {
      if (
        $body.find(".tags-suggestion-container .tags-suggestion-element")
          .length > 0
      ) {
        cy.get(".tags-suggestion-container .tags-suggestion-element", {
          timeout: 10000,
        })
          .contains(ownerName)
          .click({ force: true });
      } else {
        cy.get("#user-tags-input").type("{enter}");
      }
    });

    cy.contains(".modal-footer button", "Save", { timeout: 20000 })
      .should("be.visible")
      .and("not.be.disabled")
      .click({ force: true });

    cy.contains(".modal-title", "Assessment Users", { timeout: 20000 }).should(
      "not.exist",
    );
    listPage.waitForNoBlockingOverlay();
  }

  function clickAdjudicationActionIfEnabled(actionSelector: string): void {
    cy.get("body").then(($body) => {
      if ($body.find(actionSelector).length > 0) {
        cy.get(actionSelector, { timeout: 20000 }).then(($button) => {
          if (!$button.is(":disabled")) {
            cy.wrap($button).click({ force: true });
            confirmStatusActionIfNeeded();
          } else {
            cy.log(`Action is disabled: ${actionSelector}`);
          }
        });
      } else {
        cy.log(`Action not present: ${actionSelector}`);
      }
    });
  }

  /** Select the submissionId row and open the Approve Payments modal. */
  function selectRowAndOpenApproveModal(): void {
    // Same ordering as openStatusActionsMenu() — dismiss any transient error
    // modal before the passive wait, since the wait never clicks anything.
    detailsPage.dismissErrorModalIfPresent();
    waitForBlockingUiToClear();
    cy.contains("tr", submissionId, { timeout: 20000 })
      .scrollIntoView()
      .find(".checkbox-select")
      .click({ force: true });
    cy.contains("button", "Approve", { timeout: 20000 })
      .should("be.visible")
      .click();
    cy.contains(".modal-title", "Approve Payments", { timeout: 20000 }).should(
      "be.visible",
    );
  }

  /**
   * Validate the Approve Payments modal fields, enter an auto-generated note,
   * submit the approval and assert the modal closes.
   * @param notePrefix - Short prefix to distinguish L1 vs L2 notes (max length enforced at 50 chars total)
   */
  function validateAndSubmitApproveModal(notePrefix: string): void {
    cy.get("#ApplicationCount").should("have.value", "1");
    cy.get("#UpdateTotalAmount").should("not.have.value", "0");
    cy.get("#Note").should("be.visible");

    const approvalNote = `${notePrefix}-${submissionId}-${Date.now()}`.slice(
      0,
      50,
    );
    cy.get("#Note").clear().type(approvalNote);

    cy.get("#btnSubmitPayment")
      .should("be.visible")
      .and("not.be.disabled")
      .click();

    cy.contains(".modal-title", "Approve Payments", { timeout: 20000 }).should(
      "not.exist",
    );
    cy.log(`✅ Payment approved with note: ${approvalNote}`);
  }

  // ============ Setup ============

  before(() => {
    Cypress.config("includeShadowDom", true);
    loginIfNeeded();
  });

  beforeEach(function () {
    if (failedStep) this.skip();
  });

  afterEach(function () {
    if (
      this.currentTest?.state === "failed" &&
      this.currentTest.currentRetry() >= this.currentTest.retries()
    ) {
      failedStep = true;
    }
  });

  // ============ Dynamic Submission Fetch ============

  it("Fetch submission ID from API", () => {
    // Priority 1: ID written by the seed script when running test:approval-flow
    cy.task("readJsonIfExists", "cypress/scripts/last-submission-id.json").then(
      (result) => {
        const seeded = result as {
          submissionId?: string;
          createdAt?: string;
        } | null;
        if (seeded?.submissionId) {
          submissionId = seeded.submissionId;
          cy.log(`📌 Using seeded submission ID: ${submissionId}`);
          // Clear file to prevent reuse on the next standalone run
          cy.writeFile("cypress/scripts/last-submission-id.json", {});
          return;
        }

        // Priority 2: static override in TEST_CONFIG
        if (TEST_CONFIG.submissionId) {
          submissionId = TEST_CONFIG.submissionId;
          cy.log(`📌 Using static submission ID: ${submissionId}`);
          return;
        }

        // Priority 3: fetch the latest matching submission from the Unity API,
        // falling back to seeding a fresh one via CHEFS if none currently
        // match (e.g. every existing seeded submission has already been
        // approved by a prior run) — so this spec is self-sufficient and
        // doesn't depend on a separate seed step running first.
        cy.fetchDynamicSubmission(TEST_CONFIG.fetchOptions).then((id) => {
          if (id) {
            submissionId = id;
            cy.log(`✅ Fetched dynamic submission ID: ${submissionId}`);
            return;
          }

          cy.log(
            "⚠️ No matching submission found — seeding a fresh one via CHEFS",
          );
          cy.seedApprovalFlowSubmission().then((seededId) => {
            submissionId = seededId;
            cy.log(`✅ Seeded and using submission ID: ${submissionId}`);
          });
        });
      },
    );
  });

  // ============ Navigation & Search ============

  it("Switch to grant program", () => {
    listPage.switchToGrantProgram(TEST_CONFIG.grantProgram);
  });

  it("Search for submission", () => {
    expect(submissionId, "Submission ID should be set").to.exist;
    listPage
      .selectQuickDateRange("last30days")
      .waitForTableRefresh()
      .searchForSubmission(submissionId);
  });

  it("Assign submission on application list", () => {
    assignSubmissionFromList(TEST_CONFIG.assignOwner);
  });

  it("Select submission and open details", () => {
    dismissBlockingModalIfPresent();
    waitForSubmissionToAppearInList();
    listPage.waitForNoBlockingOverlay();

    cy.contains("#GrantApplicationsTable tbody tr td a", submissionId, {
      timeout: 20000,
    }).should("be.visible").click();
    cy.location("pathname", { timeout: 20000 }).should(
      "eq",
      "/GrantApplications/Details",
    );

    cy.get(BREADCRUMB_STATUS_SELECTOR, { timeout: 20000 })
      .should("be.visible")
      .invoke("text")
      .then((statusText) => {
        const normalized = statusText.trim().toLowerCase();
        expect(
          ["submitted", "assigned"],
          "Expected initial status to be Submitted or Assigned",
        ).to.include(normalized);
      });
  });

  // ============ Review & Assessment ============

  it("Start review from Status Actions", () => {
    clickStatusActionIfEnabled(STATUS_ACTIONS.startReview, "Start Review");
  });

  it("Complete review from Status Actions", () => {
    populateReviewFieldsRequiredForCompleteReview();
    clickStatusActionIfEnabled(
      STATUS_ACTIONS.completeReview,
      "Complete Review",
    );
  });

  it("Start assessment from Status Actions", () => {
    clickStatusActionIfEnabled(
      STATUS_ACTIONS.startAssessment,
      "Start Assessment",
    );
  });

  it("Navigate to Review and Assessment tab", () => {
    detailsPage.goToReviewAssessmentTab().verifyActiveTab("reviewAssessment");
  });

  it("Create assessment", () => {
    cy.wait(2000); // Allow assessment section to fully load
    reviewPage.scrollToAssessmentList();

    cy.get("body").then(($body) => {
      if ($body.find("#CreateButton").length > 0) {
        cy.get("#CreateButton").click({ force: true });
        cy.wait(1000); // Row creation animation can delay DOM readiness.
      } else {
        cy.log("Create Assessment button not found - may already be created");
      }
    });
  });

  it("Scoresheet number answers ignore mouse wheel and arrow keys", () => {
    reviewPage.expandAllScoresheetSections();
    reviewPage.getFirstEditableScoresheetNumberInput().then(($input) => {
      if (!$input) {
        cy.log(
          "No editable Number question on this scoresheet - skipping scroll/arrow-key check",
        );
        return;
      }
      reviewPage
        .verifyScoresheetNumberIgnoresMouseWheel($input)
        .verifyScoresheetNumberIgnoresArrowKeys($input);
    });
  });

  it("Complete assessment from adjudication action bar", () => {
    clickAdjudicationActionIfEnabled(ADJUDICATION_ACTIONS.completeAssessment);
  });

  // ============ Payment Info ============

  it("Configure payment info", () => {
    cy.reload(); // Reload to get fresh data and avoid concurrency issues
    // Every other cy.reload() in this spec is followed by this — a transient
    // auth/session error modal can appear post-reload and block the form below.
    detailsPage.dismissErrorModalIfPresent();
    cy.wait(2000); // Prevents save attempts before payment controls are initialized.
    detailsPage
      .goToPaymentInfoTab()
      .enterSupplierNumber(TEST_CONFIG.supplierNumber)
      .clickElsewhere()
      .clickPaymentInfoSave();

    // Saving the supplier number calls out to CAS to resolve it, which can
    // transiently fail with "GetAuthTokenAsync: Error retrieving Token".
    // When that happens the save silently doesn't attach a supplier, leaving
    // SupplierId empty for the rest of the flow — dismiss and retry once.
    cy.get("body").then(($body) => {
      const hasTokenError =
        $body.text().includes("GetAuthTokenAsync") ||
        $body.text().includes("Error retrieving Token");

      if (hasTokenError) {
        cy.log("⚠️ Transient CAS token error on payment save — retrying once");
        detailsPage.dismissErrorModalIfPresent();
        detailsPage
          .enterSupplierNumber(TEST_CONFIG.supplierNumber)
          .clickElsewhere()
          .clickPaymentInfoSave();
      }
    });

    // The check above can miss a CAS failure that doesn't surface
    // recognizable error text in time (observed on DEV — no error text, but
    // SupplierNumber still ended up empty downstream, and payment requests
    // fail with "supplier information is provided" once that happens).
    // The input's live value isn't authoritative — it can just echo what was
    // typed regardless of whether CAS actually confirmed it server-side — so
    // verify via a reload, the same signal ensureSiteInfoReady() relies on,
    // and retry the save once more if it's still unset.
    cy.reload();
    listPage.waitForNoBlockingOverlay();
    detailsPage.dismissErrorModalIfPresent();
    detailsPage.goToPaymentInfoTab();
    cy.get("#SupplierNumber", { timeout: 20000 })
      .invoke("val")
      .then((value) => {
        if (value) {
          return;
        }
        cy.log("⚠️ SupplierNumber still empty after reload — retrying save once more");
        detailsPage
          .enterSupplierNumber(TEST_CONFIG.supplierNumber)
          .clickElsewhere()
          .clickPaymentInfoSave();
      });
  });

  // Must use function() (not arrow) so this.skip() is accessible
  it("Validate and edit site info", function () {
    ensureSiteInfoReady();

    // Scroll #main-left (the left pane) to bring SiteInfoTable into view before
    // any row checks — the pane has its own scrollbar independent of the viewport
    cy.get("#SiteInfoTable", { timeout: 10000 }).should("exist");
    cy.get("#SiteInfoTable").then(($table) => {
      cy.get("#main-left").then(($pane) => {
        const paneTop = $pane[0].getBoundingClientRect().top;
        const tableTop = $table[0].getBoundingClientRect().top;
        $pane[0].scrollTop += tableTop - paneTop - 100;
      });
    });

    // Skip gracefully if the supplier has no site data in this environment
    cy.get("body").then(($body) => {
      const rows = $body.find("#SiteInfoTable tbody tr");
      const firstRowText = rows.first().text().replaceAll(/\s+/g, " ").trim();
      const hasTokenError =
        $body.text().includes("GetAuthTokenAsync") ||
        $body.text().includes("Error retrieving Token");
      const hasData =
        rows.length > 0 && !/no data available/i.test(firstRowText);

      if (!hasData || hasTokenError) {
        cy.log(
          "No site data available for this supplier in this environment — skipping site info validation",
        );
        this.skip();
        return;
      }

      detailsPage
        .verifySiteInfoTablePopulated()
        .verifySiteInfoTableHasData()
        .clickSiteInfoEdit()
        .waitForEditSiteModal()
        .selectPaymentGroup(TEST_CONFIG.paymentGroup)
        .clickSaveChanges();
    });
  });

  // ============ Comments & Attachments ============

  it("Add a comment", () => {
    detailsPage.dismissErrorModalIfPresent();
    rightTabPage
      .goToCommentsTab()
      .addComment(TEST_CONFIG.testComment)
      .clickSaveComment();
  });

  it("Add an attachment", () => {
    detailsPage.dismissErrorModalIfPresent();
    rightTabPage.goToAttachmentsTab();
    cy.wait(1000); // Allow tab content to load

    rightTabPage.getAttachmentsCount().then((initialCount) => {
      cy.log(`Initial attachment count: ${initialCount}`);

      const timestamp = Date.now();
      const uniqueFileName = `test-attachment-${timestamp}.txt`;

      rightTabPage.uploadUniqueAttachment(uniqueFileName, timestamp);

      cy.contains("Successful").should("be.visible");
      cy.wait(2000); // Allow UI to update after upload

      rightTabPage.getAttachmentsCount().then((newCount) => {
        cy.log(`New attachment count: ${newCount}`);
        expect(newCount).to.be.greaterThan(initialCount);
      });

      rightTabPage.verifyAttachmentExists(uniqueFileName);
      cy.screenshot("attachment-upload-complete");
    });
  });

  it("Enter approval details and save", () => {
    detailsPage.goToReviewAssessmentTab().verifyActiveTab("reviewAssessment");
    reviewPage
      .verifyFormioLoaded()
      .enterApprovedAmount(TEST_CONFIG.approvedAmount)
      .setDecisionDateToToday()
      .clickSave();
  });

  // ============ Application Approval ============

  it("Test approval workflow (confirm)", () => {
    cy.reload(); // Refresh to ensure all changes are reflected before approval
    detailsPage.dismissErrorModalIfPresent();
    waitForBlockingUiToClear();

    cy.get(BREADCRUMB_STATUS_SELECTOR, { timeout: 20000 })
      .should("be.visible")
      .invoke("text")
      .then((statusText) => {
        const currentStatus = statusText.trim().toLowerCase();

        if (currentStatus === "approved") {
          cy.log("Application is already approved");
          return;
        }

        clickStatusActionIfEnabled(
          STATUS_ACTIONS.completeAssessment,
          "Complete Assessment",
        );

        cy.get(STATUS_ACTIONS.menuButton, { timeout: 20000 })
          .filter(":visible")
          .first()
          .should("be.visible")
          .and("not.contain.text", "Processing...");

        clickStatusAction(STATUS_ACTIONS.approve);
        confirmStatusActionIfNeeded();
      });

    cy.get(BREADCRUMB_STATUS_SELECTOR, { timeout: 60000 })
      .should("be.visible")
      .invoke("text")
      .should((statusText) => {
        expect(statusText.trim().toLowerCase()).to.equal("approved");
      });
  });

  // ============ Post-Approval Verification ============

  it("Navigate back to applications list", () => {
    cy.visit(`${Cypress.expose("webapp.url")}${APPLICATIONS_PATH}`);
    listPage.switchToGrantProgram(TEST_CONFIG.grantProgram);
  });

  it("Verify application status is Approved", () => {
    expect(submissionId, "Submission ID should be set").to.exist;
    listPage
      .selectQuickDateRange("last30days")
      .waitForTableRefresh()
      .searchForSubmission(submissionId);

    cy.contains("tr", submissionId, { timeout: 20000 }).should(
      "contain.text",
      "Approved",
    );
  });

  // ============ Payment Request ============

  it("Select approved application and submit payment request", () => {
    listPage
      .waitForNoBlockingOverlay()
      .selectRowByText(submissionId)
      .clickPaymentButtonWithWait();
    listPage.waitForPaymentModalVisible();

    // Description field has a max length of 40 chars
    const paymentDescription = `AutoTest-${submissionId}`.slice(0, 40);

    // Modal uses divs (not a table) — target description input by id suffix
    cy.get("#payment-modal input[id$='__Description']")
      .should("be.visible")
      .clear()
      .type(paymentDescription);

    cy.contains("button", "Submit Payment Requests")
      .should("be.visible")
      .and("not.be.disabled")
      .click();

    listPage.verifyPaymentModalClosed();
    cy.log(`✅ Payment request submitted: ${paymentDescription}`);
  });

  // ============ L1 Payment Approval (User 1) ============

  it("Navigate to Payments tab and search for submission", () => {
    navigateToPaymentsAndSearch();
  });

  it("Select payment row and open Approve Payments modal", () => {
    selectRowAndOpenApproveModal();
  });

  it("L1 Approval - Validate modal details, enter note and approve", () => {
    validateAndSubmitApproveModal("AutoApproval");
  });

  // ============ L2 Payment Approval (User 2) ============

  it("Logout user1 and login as user2 for L2 approval", () => {
    cy.logout();
    cy.env(["test2username", "test2password"]).then(({ test2username, test2password }: any) => {
      loginIfNeeded({
        username: test2username,
        password: test2password,
      });
    });
  });

  it("Navigate to Payments tab and search for submission (L2)", () => {
    listPage.switchToGrantProgram(TEST_CONFIG.grantProgram);
    navigateToPaymentsAndSearch();
  });

  it("Select payment row and open Approve Payments modal (L2)", () => {
    selectRowAndOpenApproveModal();
  });

  it("L2 Approval - Validate modal details, enter note and approve", () => {
    validateAndSubmitApproveModal("L2Approval");
  });

  // ============ Post-L2 Validation ============

  it("Validate payment status and approval dates on Payments table", () => {
    const today = listPage.getTodayIsoLocal();

    // Re-search to ensure the table reflects the latest state after L2 approval
    cy.get("#search", { timeout: 20000 })
      .should("be.visible")
      .clear()
      .type(submissionId);

    cy.contains("tr", submissionId, { timeout: 20000 }).should(($row) => {
      const text = $row.text();
      expect(
        text.includes("Sent to Accounts Payable") ||
          text.includes("Submitted to CAS"),
        'Expected row to contain "Sent to Accounts Payable" or "Submitted to CAS"',
      ).to.be.true;
    });

    // Validate date columns by resolving each column's index from its header title
    ["Updated On", "L1 Approval Date", "L2 Approval Date"].forEach((header) => {
      cy.get(".dt-scroll-head span.dt-column-title")
        .contains(header)
        .closest("th")
        .invoke("index")
        .then((colIndex) => {
          cy.contains("tr", submissionId)
            .find("td")
            .eq(colIndex)
            .should("contain.text", today);
        });
    });
  });

  // ============ Cleanup ============

  it("Logout", () => {
    cy.logout();
  });
});
