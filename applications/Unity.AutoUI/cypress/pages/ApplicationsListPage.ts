/// <reference types="cypress" />

import { ApplicationsPage } from "./ListPages";

/**
 * ApplicationsListPage - Extended Page Object for the Grant Applications List page
 * Extends ApplicationsPage with additional functionality for:
 * - Date filters
 * - Columns menu operations
 * - Payment modal handling
 * - Table horizontal scrolling and column visibility
 */
export class ApplicationsListPage extends ApplicationsPage {
  private readonly STANDARD_TIMEOUT = 20000;
  private readonly BUTTON_TIMEOUT = 60000;

  // Date filter selectors
  private readonly dateFilters = {
    quickDateRange: "select#quickDateRange",
    submittedFromDate: "input#submittedFromDate",
    submittedToDate: "input#submittedToDate",
    spinner: 'div.spinner-grow[role="status"]',
  };

  // Quick date range option values
  private readonly quickDateRangeOptions = {
    today: "today",
    last7Days: "last7days",
    last30Days: "last30days",
    last3Months: "last3months",
    last6Months: "last6months",
    allTime: "alltime",
    custom: "custom",
  };

  // Extended action bar selectors (beyond ApplicationsPage)
  private readonly extendedActionBar = {
    customButtons: "#app_custom_buttons",
    dynamicButtonContainer: "#dynamicButtonContainerId",
    exportButton:
      "#dynamicButtonContainerId .dt-buttons button, #dynamicButtonContainerId .dt-buttons button span",
    saveViewButton: "button.grp-savedStates",
  };

  // Table scrolling selectors
  private readonly scrollTable = {
    scrollBody: ".dt-scroll-body",
    tableRows: ".dt-scroll-body tbody tr",
    scrollHead: ".dt-scroll-head",
    columnTitles: ".dt-scroll-head span.dt-column-title",
  };

  // Columns dialog selectors ("Personalize List Columns", themes/ux2/plugins/columnManager.js)
  private readonly columnsMenu = {
    dialog: ".unity-col-manager.show",
    dialogRoot: ".unity-col-manager",
    item: ".unity-col-manager .ucm-item",
    availableItem: ".unity-col-manager .ucm-available .ucm-item",
    selectedItem: ".unity-col-manager .ucm-selected .ucm-item",
    addButton: ".unity-col-manager .ucm-add",
    removeButton: ".unity-col-manager .ucm-remove",
    moveUpButton: ".unity-col-manager .ucm-up",
    moveDownButton: ".unity-col-manager .ucm-down",
    previewHeader: ".unity-col-manager .ucm-preview thead th",
    saveButton: ".unity-col-manager .ucm-save",
    cancelButton: ".unity-col-manager .ucm-cancel",
    // DataTables dropdown overlay (Save View menu)
    buttonBackground: "div.dt-button-background",
  };

  // Payment modal selectors
  private readonly paymentModal = {
    modal: "#payment-modal",
    backdrop: ".modal-backdrop",
    cancelButton: "#payment-modal .modal-footer button",
  };

  private readonly blockingUi = {
    bootstrapModal: ".modal.show",
    swalContainer: ".swal2-container",
  };

  // Grant program selectors
  private readonly grantProgram = {
    userInitials: ".unity-user-initials",
    userDropdown: "#user-dropdown a.dropdown-item",
    searchInput: "#search-grant-programs",
    programsTableRow: "#UserGrantProgramsTable tbody tr",
  };

  // Save view selectors
  private readonly saveView = {
    button: "button.grp-savedStates",
    resetOption: "a.dropdown-item",
  };

  constructor() {
    super();
  }

  // ============ Date Filter Methods ============

  /**
   * Select a quick date range from the dropdown
   * @param range - One of: "today", "last7days", "last30days", "last3months", "last6months", "alltime", "custom"
   */
  selectQuickDateRange(
    range:
      | "today"
      | "last7days"
      | "last30days"
      | "last3months"
      | "last6months"
      | "alltime"
      | "custom",
  ): this {
    this.waitForNoBlockingOverlay();
    cy.get(this.dateFilters.quickDateRange, { timeout: this.STANDARD_TIMEOUT })
      .scrollIntoView()
      .should("be.visible")
      .and("not.be.disabled")
      .select(range);
    return this;
  }

  /**
   * Select "Last 6 months" from quick date range (default)
   */
  selectLast6Months(): this {
    return this.selectQuickDateRange("last6months");
  }

  /**
   * Select "All time" from quick date range
   */
  selectAllTime(): this {
    return this.selectQuickDateRange("alltime");
  }

  /**
   * Verify the quick date range dropdown has expected value
   */
  verifyQuickDateRangeValue(
    expectedValue:
      | "today"
      | "last7days"
      | "last30days"
      | "last3months"
      | "last6months"
      | "alltime"
      | "custom",
  ): this {
    cy.get(this.dateFilters.quickDateRange, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("have.value", expectedValue);
    return this;
  }

  /**
   * Set the Submitted From Date filter (for custom date range)
   * @deprecated Use selectQuickDateRange() instead. This method is for custom date ranges only.
   */
  setSubmittedFromDate(date: string): this {
    cy.get(this.dateFilters.submittedFromDate, {
      timeout: this.STANDARD_TIMEOUT,
    })
      .scrollIntoView()
      .should("be.visible")
      .click()
      .clear()
      .type(date)
      .trigger("change")
      .blur()
      .should("have.value", date);
    return this;
  }

  /**
   * Set the Submitted To Date filter
   */
  setSubmittedToDate(date: string): this {
    cy.get(this.dateFilters.submittedToDate, { timeout: this.STANDARD_TIMEOUT })
      .scrollIntoView()
      .should("be.visible")
      .click()
      .clear()
      .type(date)
      .trigger("change")
      .blur()
      .should("have.value", date);
    return this;
  }

  /**
   * Wait for table refresh (spinner to be hidden or already gone).
   *
   * On a fast response the spinner can show and be removed from the DOM
   * entirely between Cypress's retry polls, so requiring it to exist (the
   * previous `cy.get(spinner)`) intermittently times out with "never found
   * it" even though the refresh genuinely completed. Querying through the
   * body and tolerating zero matches treats "removed" and "hidden" as the
   * same successful not-loading state.
   */
  waitForTableRefresh(): this {
    cy.get("body", { timeout: this.STANDARD_TIMEOUT }).should(($body) => {
      const $spinner = $body.find(this.dateFilters.spinner);
      const notLoading = $spinner.length === 0 || !$spinner.is(":visible");
      expect(notLoading, "table-refresh spinner should be hidden or removed").to.be.true;
    });
    return this;
  }

  /**
   * Get today's date in ISO local format (YYYY-MM-DD)
   */
  getTodayIsoLocal(): string {
    const d = new Date();
    const pad2 = (n: number) => String(n).padStart(2, "0");
    return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`;
  }

  // ============ Search Methods ============

  /**
   * Search for a submission by ID
   */
  searchForSubmission(submissionId: string): this {
    cy.get("#search", { timeout: this.STANDARD_TIMEOUT })
      .clear()
      .type(submissionId);
    this.waitForTableRefresh();
    return this;
  }

  /**
   * Select a row by matching text content
   */
  selectRowByText(text: string): this {
    this.waitForNoBlockingOverlay();
    cy.contains("#GrantApplicationsTable tbody tr", text, {
      timeout: this.STANDARD_TIMEOUT,
    }).within(() => {
      cy.get(".checkbox-select.chkbox").should("be.visible").check();
    });
    cy.contains("#GrantApplicationsTable tbody tr", text, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("have.class", "selected");
    return this;
  }

  /**
   * Click the OPEN button (external link) to navigate to application details.
   *
   * ActionBar/Default.js's click handler calls
   * `window.open(applicationUrl, '_blank', 'noopener,noreferrer')`. Cypress
   * normally redirects a `window.open('_blank', ...)` call into the current
   * tab so a test can keep following it, but the `noopener` flag defeats
   * that — it creates a genuinely separate browsing context Cypress has no
   * handle on, so the click fires but the tab Cypress is watching never
   * navigates. Stubbing `window.open` on the page before the click (so it
   * sets `location.href` directly instead of calling the real, un-followable
   * browser API) is the standard Cypress pattern for this exact limitation —
   * see https://docs.cypress.io/app/references/trade-offs#Only-one-tab.
   */
  clickOpenButton(): this {
    cy.window().then((win) => {
      cy.stub(win, "open").callsFake((url: string) => {
        win.location.href = url;
      });
    });

    cy.get("#externalLink", { timeout: this.STANDARD_TIMEOUT })
      .should("exist")
      .should("be.visible")
      .click();

    return this;
  }

  // ============ Extended Table Methods ============

  /**
   * Verify table has rows (using scroll body selector)
   */
  verifyTableHasData(): this {
    cy.get(this.scrollTable.tableRows, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("have.length.greaterThan", 1);
    return this;
  }

  /**
   * Dispatch a native mouse click sequence against the current target cell.
   * This avoids Cypress holding a stale DOM reference while DataTables redraws.
   */
  private clickRowCellNative(rowIndex: number, withCtrl = false): this {
    this.waitForNoBlockingOverlay();

    cy.window({ log: false }).then((win: Cypress.AUTWindow) => {
      cy.get(this.scrollTable.tableRows, {
        timeout: this.STANDARD_TIMEOUT,
      })
        .should("have.length.greaterThan", rowIndex)
        .eq(rowIndex)
        .should("exist")
        .then(($row: JQuery<HTMLElement>) => {
          const $cell = $row.find("td").not(":has(a)").first();

          expect(
            $cell.length,
            `row ${rowIndex} should contain at least one non-link cell`,
          ).to.be.greaterThan(0);

          const cell = $cell[0] as HTMLElement;

          cell.scrollIntoView({
            block: "center",
            inline: "nearest",
          });

          const eventInit: MouseEventInit = {
            bubbles: true,
            cancelable: true,
            view: win,
            ctrlKey: withCtrl,
            metaKey: withCtrl,
            button: 0,
            buttons: 1,
          };

          cell.dispatchEvent(new win.MouseEvent("mouseover", eventInit));
          cell.dispatchEvent(new win.MouseEvent("mousemove", eventInit));
          cell.dispatchEvent(new win.MouseEvent("mousedown", eventInit));
          cell.dispatchEvent(new win.MouseEvent("mouseup", eventInit));
          cell.dispatchEvent(new win.MouseEvent("click", eventInit));
        });
    });

    return this;
  }

  /**
   * Select a row by index (clicks on a non-link cell)
   */
  selectRowByIndex(rowIndex: number, withCtrl = false): this {
    return this.clickRowCellNative(rowIndex, withCtrl);
  }

  /**
   * Select multiple rows by indices
   */
  selectMultipleRows(indices: number[]): this {
    indices.forEach((index, i) => {
      this.selectRowByIndex(index, i > 0);
    });
    return this;
  }

  /**
   * Scroll table horizontally to a specific position
   */
  scrollTableHorizontally(x: number): this {
    cy.get(this.scrollTable.scrollBody, { timeout: this.STANDARD_TIMEOUT })
      .should("exist")
      .scrollTo(x, 0, { duration: 0, ensureScrollable: false });
    return this;
  }

  /**
   * Get visible header titles from the table
   */
  getVisibleHeaderTitles(): Cypress.Chainable<string[]> {
    return cy
      .get(this.scrollTable.columnTitles, { timeout: this.STANDARD_TIMEOUT })
      .then(($els: JQuery<HTMLElement>) => {
        const titles: string[] = Cypress.$($els)
          .toArray()
          .map((el: HTMLElement) =>
            (el.textContent || "").replaceAll(/\s+/g, " ").trim(),
          )
          .filter((t: string) => t.length > 0);
        return titles;
      });
  }

  /**
   * Assert that visible headers include expected columns (case-insensitive)
   */
  assertVisibleHeadersInclude(expected: string[]): this {
    this.getVisibleHeaderTitles().then((titles: string[]) => {
      const titlesLower = titles.map((t: string) => t.toLowerCase());
      expected.forEach((e: string) => {
        expect(titlesLower, `visible headers should include "${e}"`).to.include(
          e.toLowerCase(),
        );
      });
    });
    return this;
  }

  // ============ Extended Action Bar Methods ============

  /**
   * Scroll to and verify action bar exists
   */
  verifyActionBarExists(): this {
    cy.get(this.extendedActionBar.customButtons, {
      timeout: this.STANDARD_TIMEOUT,
    })
      .should("exist")
      .scrollIntoView();
    return this;
  }

  /**
   * Click the Payment button (extended with visibility checks)
   */
  clickPaymentButtonWithWait(): this {
    this.waitForNoBlockingOverlay();
    cy.get("#applicationPaymentRequest", { timeout: this.BUTTON_TIMEOUT })
      .should("be.visible")
      .and("not.be.disabled")
      .click();
    return this;
  }

  /**
   * Verify Export button is visible
   */
  verifyExportButtonVisible(): this {
    cy.contains(this.extendedActionBar.exportButton, "Export", {
      timeout: this.STANDARD_TIMEOUT,
      matchCase: false,
    })
      .scrollIntoView()
      .should("be.visible");
    return this;
  }

  /**
   * Verify Save View button is visible
   */
  verifySaveViewButtonVisible(): this {
    cy.contains(
      "#dynamicButtonContainerId button.grp-savedStates",
      "Save View",
      { timeout: this.STANDARD_TIMEOUT },
    ).should("be.visible");
    return this;
  }

  /**
   * Verify Columns button is visible
   */
  verifyColumnsButtonVisible(): this {
    cy.contains(
      "#dynamicButtonContainerId .dt-buttons button, #dynamicButtonContainerId .dt-buttons button span",
      "Columns",
      { timeout: this.STANDARD_TIMEOUT, matchCase: false },
    )
      .scrollIntoView()
      .should("be.visible");
    return this;
  }

  /**
   * Verify dynamic button container exists
   */
  verifyDynamicButtonContainerExists(): this {
    cy.get(this.extendedActionBar.dynamicButtonContainer, {
      timeout: this.STANDARD_TIMEOUT,
    })
      .should("exist")
      .scrollIntoView();
    return this;
  }

  // ============ Payment Modal Methods ============

  /**
   * Wait for payment modal to be visible
   */
  waitForPaymentModalVisible(): this {
    cy.get(this.paymentModal.modal, { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .and("have.class", "show");
    cy.get(this.paymentModal.backdrop, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("exist");
    return this;
  }

  /**
   * Wait for blocking modal overlays to clear before interacting with list controls.
   */
  waitForNoBlockingOverlay(): this {
    cy.get(this.blockingUi.swalContainer, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("not.exist");

    cy.get(this.blockingUi.bootstrapModal, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("not.exist");

    cy.get(this.paymentModal.backdrop, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("not.exist");
    return this;
  }

  /**
   * Close payment modal using multiple strategies
   */
  closePaymentModal(): this {
    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      if ($body.find(`${this.paymentModal.modal}.show`).length === 0) {
        return;
      }

      const $cancelBtn = $body
        .find(this.paymentModal.cancelButton)
        .filter((_: number, el: HTMLElement) =>
          (el.textContent || "").includes("Cancel"),
        );

      if ($cancelBtn.length > 0) {
        cy.wrap($cancelBtn.first()).scrollIntoView().click({ force: true });
      }
    });

    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      if ($body.find(`${this.paymentModal.modal}.show`).length > 0) {
        cy.get("body").type("{esc}", { force: true });
      }
    });

    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      if (
        $body.find(`${this.paymentModal.modal}.show`).length > 0 &&
        $body.find(this.paymentModal.backdrop).length > 0
      ) {
        cy.get(this.paymentModal.backdrop).first().click("topLeft", {
          force: true,
        });
      }
    });

    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      if ($body.find(`${this.paymentModal.modal}.show`).length > 0) {
        cy.window().then((win: Cypress.AUTWindow) => {
          try {
            // eslint-disable-next-line @typescript-eslint/no-explicit-any
            const windowWithModal = win as any;
            if (typeof windowWithModal.closePaymentModal === "function") {
              windowWithModal.closePaymentModal();
            }
          } catch {
            /* ignore */
          }

          // eslint-disable-next-line @typescript-eslint/no-explicit-any
          const $ = (win as any).jQuery || (win as any).$;
          if ($) {
            try {
              $(this.paymentModal.modal)
                .removeClass("show")
                .attr("aria-hidden", "true")
                .css("display", "none");
              $(this.paymentModal.backdrop).remove();
              $("body").removeClass("modal-open").css("overflow", "");
            } catch {
              /* ignore */
            }
          }
        });
      }
    });

    return this.verifyPaymentModalClosed();
  }

  /**
   * Verify payment modal is closed
   */
  verifyPaymentModalClosed(): this {
    cy.get(this.paymentModal.modal, { timeout: this.STANDARD_TIMEOUT }).should(
      ($m: JQuery<HTMLElement>) => {
        const isHidden = !$m.is(":visible") || !$m.hasClass("show");
        expect(isHidden, "payment-modal hidden or not shown").to.eq(true);
      },
    );

    cy.get(this.paymentModal.backdrop, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("not.exist");

    cy.get(this.blockingUi.bootstrapModal, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("not.exist");
    return this;
  }

  /**
   * Close any open dropdowns or modals
   */
  closeOpenDropdowns(): this {
    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      if ($body.find(this.columnsMenu.buttonBackground).length > 0) {
        cy.get(this.columnsMenu.buttonBackground).click({ force: true });
      }
      if ($body.find(this.columnsMenu.dialog).length > 0) {
        this.cancelColumnsMenu();
      }
    });
    return this;
  }

  /**
   * Open Save View dropdown and reset to default
   */
  resetToDefaultView(): this {
    cy.get(this.saveView.button, { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .and("contain.text", "Save View")
      .click();

    cy.contains(this.saveView.resetOption, "Reset to Default View", {
      timeout: this.STANDARD_TIMEOUT,
    })
      .should("be.visible")
      .click();

    // Wait for table to rebuild
    cy.get(this.scrollTable.columnTitles, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("have.length.gt", 5);
    return this;
  }

  /**
   * Open the Columns dialog ("Personalize List Columns")
   */
  openColumnsMenu(): this {
    cy.contains(
      "#dynamicButtonContainerId .dt-buttons button, #dynamicButtonContainerId .dt-buttons button span",
      "Columns",
      { timeout: this.STANDARD_TIMEOUT, matchCase: false },
    )
      .scrollIntoView()
      .should("be.visible")
      .click();

    // Wait for the dialog to be shown and both lists to be fully populated
    cy.get(this.columnsMenu.dialog, { timeout: this.STANDARD_TIMEOUT }).should(
      "be.visible",
    );
    cy.get(this.columnsMenu.item, {
      timeout: this.STANDARD_TIMEOUT,
    }).should("have.length.gt", 50);
    return this;
  }

  /** Exact, case-insensitive match on a column item's label */
  private columnLabelPattern(label: string): RegExp {
    const escaped = label.replaceAll(/[.*+?^${}()|[\]\\]/g, String.raw`\$&`);
    return new RegExp(`^\\s*${escaped}\\s*$`, "i");
  }

  /**
   * Toggle a column in the Columns dialog: double-click moves it between
   * Available (hidden) and Selected (displayed).
   */
  clickColumnsItem(label: string): this {
    cy.contains(this.columnsMenu.item, this.columnLabelPattern(label), {
      timeout: this.STANDARD_TIMEOUT,
    })
      .scrollIntoView()
      .should("be.visible")
      .dblclick();
    return this;
  }

  /**
   * Toggle multiple columns (each one moves to the other list)
   */
  toggleColumns(columns: string[]): this {
    columns.forEach((column) => {
      this.clickColumnsItem(column);
    });
    return this;
  }

  /**
   * Select (single click) a column item in the Columns dialog
   */
  selectColumnsItem(label: string): this {
    cy.contains(this.columnsMenu.item, this.columnLabelPattern(label), {
      timeout: this.STANDARD_TIMEOUT,
    })
      .scrollIntoView()
      .click();
    return this;
  }

  /** Click the Add (›), Remove (‹), Move up (˄) or Move down (˅) button */
  clickColumnsButton(button: "add" | "remove" | "up" | "down"): this {
    const selector = {
      add: this.columnsMenu.addButton,
      remove: this.columnsMenu.removeButton,
      up: this.columnsMenu.moveUpButton,
      down: this.columnsMenu.moveDownButton,
    }[button];
    cy.get(selector).should("be.enabled").click();
    return this;
  }

  /** Labels in the Available list, top to bottom */
  getAvailableColumns(): Cypress.Chainable<string[]> {
    return cy
      .get(this.columnsMenu.availableItem)
      .then(($els) => $els.toArray().map((el) => (el.textContent || "").trim()));
  }

  /** Labels in the Selected list, top to bottom */
  getSelectedColumns(): Cypress.Chainable<string[]> {
    return cy
      .get(this.columnsMenu.selectedItem)
      .then(($els) => $els.toArray().map((el) => (el.textContent || "").trim()));
  }

  /** Header labels shown in the Columns Preview */
  getColumnsPreview(): Cypress.Chainable<string[]> {
    return cy
      .get(this.columnsMenu.previewHeader)
      .then(($els) => $els.toArray().map((el) => (el.textContent || "").trim()));
  }

  /**
   * Save the Columns dialog and wait for it to close
   */
  saveColumnsMenu(): this {
    cy.get(this.columnsMenu.saveButton).should("be.enabled").click();
    cy.get(this.columnsMenu.dialogRoot, { timeout: this.STANDARD_TIMEOUT }).should(
      "not.exist",
    );
    return this;
  }

  /**
   * Cancel the Columns dialog (discarding changes) and wait for it to close
   */
  cancelColumnsMenu(): this {
    cy.get(this.columnsMenu.cancelButton).click();
    cy.get(this.columnsMenu.dialogRoot, { timeout: this.STANDARD_TIMEOUT }).should(
      "not.exist",
    );
    return this;
  }

  /**
   * Close the Columns dialog, applying the changes (alias of saveColumnsMenu)
   */
  closeColumnsMenu(): this {
    return this.saveColumnsMenu();
  }

  // ============ Grant Program Methods ============

  /**
   * Switch to a specific grant program if available
   * Note: Consider using NavigationPage.switchToTenantIfAvailable() for consistency
   */
  switchToGrantProgram(programName: string): this {
    cy.get("body").then(($body: JQuery<HTMLBodyElement>) => {
      const hasUserInitials =
        $body.find(this.grantProgram.userInitials).length > 0;

      if (!hasUserInitials) {
        cy.log("Skipping tenant switch: no user initials menu found");
        return;
      }

      cy.get(this.grantProgram.userInitials).click();

      cy.get("body").then(($body2: JQuery<HTMLBodyElement>) => {
        const switchLink = $body2
          .find(this.grantProgram.userDropdown)
          .filter((_: number, el: HTMLElement) => {
            return (el.textContent || "").trim() === "Switch Grant Programs";
          });

        if (switchLink.length === 0) {
          cy.log(
            'Skipping tenant switch: "Switch Grant Programs" not present for this user/session',
          );
          cy.get("body").click(0, 0);
          return;
        }

        cy.wrap(switchLink.first()).click();

        cy.url({ timeout: this.STANDARD_TIMEOUT }).should(
          "include",
          "/GrantPrograms",
        );

        cy.get(this.grantProgram.searchInput, {
          timeout: this.STANDARD_TIMEOUT,
        })
          .should("be.visible")
          .clear()
          .type(programName);

        cy.contains(this.grantProgram.programsTableRow, programName, {
          timeout: this.STANDARD_TIMEOUT,
        })
          .should("exist")
          .within(() => {
            cy.contains("button", "Select").should("be.enabled").click();
          });

        cy.location("pathname", { timeout: this.STANDARD_TIMEOUT }).should(
          (p: string) => {
            expect(
              p.indexOf("/GrantApplications") >= 0 || p.indexOf("/auth/") >= 0,
            ).to.eq(true);
          },
        );
      });
    });
    return this;
  }
}
