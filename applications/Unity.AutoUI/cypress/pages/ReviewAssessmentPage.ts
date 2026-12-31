/// <reference types="cypress" />

import { BasePage } from "./BasePage";

/**
 * ReviewAssessmentPage - Page Object for the Review & Assessment tab
 * Handles form fields inside shadow DOM (Form.io)
 */
export class ReviewAssessmentPage extends BasePage {
  private readonly STANDARD_TIMEOUT = 20000;

  // Tab container selectors
  private readonly containers = {
    detailsTabContent: "#detailsTabContent",
    submissionTab: "#nav-summery",
    reviewAssessmentTab: "#nav-review-and-assessment",
    formioContainer: "#formio",
  };

  // Section header selectors (card headers)
  private readonly sections = {
    introduction: 'h4.card-title:contains("1. INTRODUCTION")',
    eligibility: 'h4.card-title:contains("2. ELIGIBILITY")',
    applicantInfo: 'h4.card-title:contains("3. APPLICANT INFORMATION")',
    projectInfo: 'h4.card-title:contains("4. PROJECT INFORMATION")',
    projectTimelines: 'h4.card-title:contains("5. PROJECT TIMELINES")',
    projectBudget: 'h4.card-title:contains("6. PROJECT BUDGET")',
    attestation: 'h4.card-title:contains("7. ATTESTATION")',
  };

  // Organization Info panel selectors (using name attribute)
  private readonly organizationInfo = {
    applicantName: 'input[name="data[_ApplicantName]"]',
    registeredBusinessName: 'input[name="data[_dateExtractBusinessName]"]',
    registeredBusinessNumber: 'input[name="data[_registeredBusinessNumber]"]',
    businessName: 'input[name="data[_OrganizationName]"]',
    organizationType: 'select[name="data[_OrganizationType]"]',
    orgBookStatus: 'select[name="data[_OrgBookStatus]"]',
    riskRanking: 'select[name="data[_riskRanking]"]',
    sector: 'select[name="data[sector]"]',
    subsector: 'select[name="data[subsector]"]',
    otherSubsector: 'textarea[name="data[_OtherSubSector]"]',
  };

  // Contact Info panel selectors
  private readonly contactInfo = {
    contactName: 'input[name="data[_ContactName]"]',
    contactTitle: 'input[name="data[_ContactTitle]"]',
    contactEmail: 'input[name="data[_ContactEmail]"]',
    contactPhonePrimary: 'input[name="data[_ContactPhoneNumberPrimary]"]',
    contactPhoneSecondary: 'input[name="data[_ContactPhoneNumberSecondary]"]',
  };

  // Mailing Address panel selectors
  private readonly mailingAddress = {
    unit: 'input[name="data[_MailingAddressUnit]"]',
    street1: 'input[name="data[_MailingAddressStreet1]"]',
    street2: 'input[name="data[_MailingAddressStreet2]"]',
    city: 'input[name="data[_MailingAddressCity]"]',
    province: 'select[name="data[_MailingAddressProvince]"]',
    postalCode: 'input[name="data[_MailingAddressPostalCode]"]',
  };

  // Project Info selectors
  private readonly projectInfo = {
    projectName: 'input[name="data[_ProjectName]"]',
    projectDescription: 'textarea[name="data[_ProjectDescription]"]',
    economicRegion: 'select[name="data[_EconomicRegion]"]',
    regionalDistrict: 'select[name="data[_RegionalDistrict]"]',
    community: 'select[name="data[_Community]"]',
  };

  // Project Budget selectors
  private readonly projectBudget = {
    requestedAmount: 'input[name="data[_RequestedAmount]"]',
    totalProjectBudget: 'input[name="data[_TotalProjectBudget]"]',
  };

  // Assessment selectors
  private readonly assessment = {
    approvedAmount: '#ApprovalView_ApprovedAmount',
    decisionDate: '#ApprovalView_FinalDecisionDate',
    saveButton: 'button:contains("Save")',
    // Assessment List view buttons
    createAssessmentButton: '#CreateButton',
    completeAssessmentButton: '#CompleteButton',
    assessmentMainView: '#assessmentMainView',
  };

  // Scoresheet (AssessmentScoresWidget) selectors
  private readonly scoresheet = {
    widgetArea: '#assessmentScoresWidgetArea',
    expandAllButton: '#btn-expand-all',
    numberInput: 'input.answer-number-input',
  };

  constructor() {
    super();
  }

  // ============ Section Methods ============

  /**
   * Expand a section by clicking its header
   */
  expandSection(
    sectionName:
      | "introduction"
      | "eligibility"
      | "applicantInfo"
      | "projectInfo"
      | "projectTimelines"
      | "projectBudget"
      | "attestation"
  ): this {
    cy.contains("h4.card-title", this.getSectionTitle(sectionName), {
      timeout: this.STANDARD_TIMEOUT,
    })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  /**
   * Get the full section title text
   */
  private getSectionTitle(sectionName: string): string {
    const titles: Record<string, string> = {
      introduction: "1. INTRODUCTION",
      eligibility: "2. ELIGIBILITY",
      applicantInfo: "3. APPLICANT INFORMATION",
      projectInfo: "4. PROJECT INFORMATION",
      projectTimelines: "5. PROJECT TIMELINES",
      projectBudget: "6. PROJECT BUDGET",
      attestation: "7. ATTESTATION",
    };
    return titles[sectionName] || sectionName;
  }

  /**
   * Verify a section exists
   */
  verifySectionExists(
    sectionName:
      | "introduction"
      | "eligibility"
      | "applicantInfo"
      | "projectInfo"
      | "projectTimelines"
      | "projectBudget"
      | "attestation"
  ): this {
    cy.contains("h4.card-title", this.getSectionTitle(sectionName), {
      timeout: this.STANDARD_TIMEOUT,
    }).should("exist");
    return this;
  }

  // ============ Organization Info Methods ============

  /**
   * Get applicant name value
   */
  getApplicantName(): Cypress.Chainable<string> {
    return cy
      .get(this.organizationInfo.applicantName, { timeout: this.STANDARD_TIMEOUT })
      .invoke("val")
      .then((val) => String(val));
  }

  /**
   * Verify applicant name
   */
  verifyApplicantName(expectedValue: string): this {
    cy.get(this.organizationInfo.applicantName, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Get registered business name
   */
  getRegisteredBusinessName(): Cypress.Chainable<string> {
    return cy
      .get(this.organizationInfo.registeredBusinessName, { timeout: this.STANDARD_TIMEOUT })
      .invoke("val")
      .then((val) => String(val));
  }

  /**
   * Verify registered business name
   */
  verifyRegisteredBusinessName(expectedValue: string): this {
    cy.get(this.organizationInfo.registeredBusinessName, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Get registered business number
   */
  getRegisteredBusinessNumber(): Cypress.Chainable<string> {
    return cy
      .get(this.organizationInfo.registeredBusinessNumber, { timeout: this.STANDARD_TIMEOUT })
      .invoke("val")
      .then((val) => String(val));
  }

  /**
   * Verify registered business number
   */
  verifyRegisteredBusinessNumber(expectedValue: string): this {
    cy.get(this.organizationInfo.registeredBusinessNumber, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  // ============ Contact Info Methods ============

  /**
   * Verify contact name
   */
  verifyContactName(expectedValue: string): this {
    cy.get(this.contactInfo.contactName, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify contact title
   */
  verifyContactTitle(expectedValue: string): this {
    cy.get(this.contactInfo.contactTitle, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify contact email
   */
  verifyContactEmail(expectedValue: string): this {
    cy.get(this.contactInfo.contactEmail, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify contact phone primary
   */
  verifyContactPhonePrimary(expectedValue: string): this {
    cy.get(this.contactInfo.contactPhonePrimary, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify contact phone secondary
   */
  verifyContactPhoneSecondary(expectedValue: string): this {
    cy.get(this.contactInfo.contactPhoneSecondary, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  // ============ Mailing Address Methods ============

  /**
   * Verify mailing address city
   */
  verifyMailingCity(expectedValue: string): this {
    cy.get(this.mailingAddress.city, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify mailing address street 1
   */
  verifyMailingStreet1(expectedValue: string): this {
    cy.get(this.mailingAddress.street1, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify mailing address postal code
   */
  verifyMailingPostalCode(expectedValue: string): this {
    cy.get(this.mailingAddress.postalCode, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  // ============ Panel Methods ============

  /**
   * Expand Organization Info panel
   */
  expandOrganizationInfoPanel(): this {
    cy.contains(".card-header", "Organization Info", { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  /**
   * Expand Contact Info panel
   */
  expandContactInfoPanel(): this {
    cy.contains(".card-header", "Contact Info", { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  /**
   * Expand Mailing Address panel
   */
  expandMailingAddressPanel(): this {
    cy.contains(".card-header", "Mailing Address", { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  // ============ Verification Methods ============

  /**
   * Verify all main sections are present
   */
  verifyAllSectionsPresent(): this {
    this.verifySectionExists("introduction");
    this.verifySectionExists("eligibility");
    this.verifySectionExists("applicantInfo");
    this.verifySectionExists("projectInfo");
    this.verifySectionExists("projectTimelines");
    this.verifySectionExists("projectBudget");
    this.verifySectionExists("attestation");
    return this;
  }

  /**
   * Verify formio container is loaded
   */
  verifyFormioLoaded(): this {
    cy.get(this.containers.formioContainer, { timeout: this.STANDARD_TIMEOUT })
      .should("exist");
    return this;
  }

  /**
   * Get field value by name attribute
   */
  getFieldValue(fieldName: string): Cypress.Chainable<string> {
    return cy
      .get(`input[name="data[${fieldName}]"]`, { timeout: this.STANDARD_TIMEOUT })
      .invoke("val")
      .then((val) => String(val));
  }

  /**
   * Verify field value by name attribute
   */
  verifyFieldValue(fieldName: string, expectedValue: string): this {
    cy.get(`input[name="data[${fieldName}]"]`, { timeout: this.STANDARD_TIMEOUT })
      .should("have.value", expectedValue);
    return this;
  }

  /**
   * Verify select field has expected text (for Choices.js dropdowns)
   */
  verifySelectFieldText(fieldName: string, expectedText: string): this {
    cy.get(`select[name="data[${fieldName}]"]`, { timeout: this.STANDARD_TIMEOUT })
      .parent()
      .find(".choices__item--selectable")
      .should("contain.text", expectedText);
    return this;
  }

  // ============ Assessment Methods ============

  /**
   * Enter approved amount
   */
  enterApprovedAmount(amount: string): this {
    cy.get(this.assessment.approvedAmount, { timeout: this.STANDARD_TIMEOUT })
      .clear()
      .type(amount);
    return this;
  }

  /**
   * Set decision date to today (format: YYYY-MM-DD)
   */
  setDecisionDateToToday(): this {
    const now = new Date();
    const yyyy = now.getFullYear();
    const mm = String(now.getMonth() + 1).padStart(2, "0");
    const dd = String(now.getDate()).padStart(2, "0");
    const today = `${yyyy}-${mm}-${dd}`;
    cy.get(this.assessment.decisionDate, { timeout: this.STANDARD_TIMEOUT })
      .clear()
      .type(today);
    return this;
  }

  /**
   * Set decision date to a specific date
   */
  setDecisionDate(date: string): this {
    cy.get(this.assessment.decisionDate, { timeout: this.STANDARD_TIMEOUT })
      .clear()
      .type(date);
    return this;
  }

  /**
   * Click Save button
   */
  clickSave(): this {
    cy.contains("button", "Save", { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  /**
   * Scroll to Assessment List section
   */
  scrollToAssessmentList(): this {
    cy.get(this.assessment.assessmentMainView, { timeout: this.STANDARD_TIMEOUT })
      .scrollIntoView();
    return this;
  }

  /**
   * Click Create Assessment button in Assessment List view
   */
  clickCreateAssessment(): this {
    cy.get(this.assessment.createAssessmentButton, { timeout: this.STANDARD_TIMEOUT })
      .should("be.visible")
      .click({ force: true });
    return this;
  }

  /**
   * Click Complete Assessment button in Assessment List view
   */
  clickCompleteAssessment(): this {
    cy.get(this.assessment.completeAssessmentButton, { timeout: this.STANDARD_TIMEOUT })
      .should("not.be.disabled")
      .click({ force: true });
    return this;
  }

  // ============ Scoresheet Methods ============

  /**
   * Expand every scoresheet section so its answer inputs are visible.
   * No-op when the scoresheet has no Expand All button (no scoresheet assigned).
   */
  expandAllScoresheetSections(): this {
    cy.get(this.scoresheet.widgetArea, { timeout: this.STANDARD_TIMEOUT }).then(
      ($area) => {
        if ($area.find(this.scoresheet.expandAllButton).length > 0) {
          cy.get(this.scoresheet.expandAllButton).click({ force: true });
        }
      }
    );
    return this;
  }

  /**
   * Yield the first enabled scoresheet Number answer input, or null when the
   * scoresheet has none (the tenant's scoresheet may not include a Number question,
   * or the current user is not the assessor).
   */
  getFirstEditableScoresheetNumberInput(): Cypress.Chainable<JQuery<HTMLElement> | null> {
    return cy
      .get(this.scoresheet.widgetArea, { timeout: this.STANDARD_TIMEOUT })
      .then(($area) => {
        const $inputs = $area.find(`${this.scoresheet.numberInput}:not(:disabled)`);
        return $inputs.length > 0 ? $inputs.first() : null;
      }) as Cypress.Chainable<JQuery<HTMLElement> | null>;
  }

  /**
   * Verify the mouse wheel cannot change a focused scoresheet Number answer:
   * the input must give up focus on wheel (so the browser scrolls the page
   * instead of stepping the value) and its value must be unchanged.
   */
  verifyScoresheetNumberIgnoresMouseWheel($input: JQuery<HTMLElement>): this {
    cy.wrap($input).scrollIntoView().focus().should("have.focus");
    cy.wrap($input)
      .invoke("val")
      .then((original) => {
        cy.wrap($input).trigger("wheel", { deltaY: -100, force: true });
        cy.wrap($input).should("not.have.focus");
        cy.wrap($input).trigger("wheel", { deltaY: 100, force: true });
        cy.wrap($input).should("have.value", String(original ?? ""));
      });
    return this;
  }

  /**
   * Verify the Up/Down arrow keys cannot step a scoresheet Number answer.
   */
  verifyScoresheetNumberIgnoresArrowKeys($input: JQuery<HTMLElement>): this {
    cy.wrap($input)
      .invoke("val")
      .then((original) => {
        // The handler must cancel the keydown, which is what stops the browser
        // from stepping the value; synthetic events alone don't step it.
        cy.wrap($input).then(($el) => {
          ["ArrowUp", "ArrowDown"].forEach((key) => {
            const event = new KeyboardEvent("keydown", {
              key,
              bubbles: true,
              cancelable: true,
            });
            $el[0].dispatchEvent(event);
            expect(event.defaultPrevented, `${key} keydown is cancelled`).to.be.true;
          });
        });
        cy.wrap($input)
          .focus()
          .type("{uparrow}{uparrow}{downarrow}", { force: true })
          .should("have.value", String(original ?? ""));
        cy.wrap($input).blur();
      });
    return this;
  }
}
