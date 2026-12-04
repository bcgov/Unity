/**
 * Options for registering a dirty-state source with FormTracker.
 * Exactly one tracking mode applies, chosen in this order:
 * 1. Provider - `isDirty` is supplied and is evaluated whenever the tracker needs the current state.
 * 2. Snapshot - `form` is supplied; its named field values are snapshotted and later compared to that baseline.
 * 3. Manual - neither is supplied; the owner calls `FormTracker.setDirty(key, ...)` to change the state.
 * @typedef {Object} FormTrackerRegistration
 * @property {Element|JQuery|string} [element] - Element that owns the tracked state, used to locate its tab
 *   and to ignore the entry once the element leaves the DOM. Selectors are resolved on every evaluation, so
 *   they survive widget re-renders. Defaults to `form` in snapshot mode.
 * @property {() => boolean} [isDirty] - Returns whether the source currently has unsaved changes.
 * @property {HTMLFormElement|Element|JQuery|string} [form] - Form or container whose named fields are snapshotted.
 * @property {string} [label] - Localized section name listed in the unsaved-changes dialog.
 */

/**
 * Text shown by FormTracker. Unspecified values fall back to ABP's AbpUi resource.
 * @typedef {Object} FormTrackerText
 * @property {string} [title] - Dialog title.
 * @property {string} [message] - Dialog message.
 * @property {string} [sectionsHeading] - Heading shown above the list of sections with unsaved changes.
 * @property {string} [confirm] - Button that discards changes and continues navigating.
 * @property {string} [cancel] - Button that closes the dialog and keeps the user on the page.
 * @property {string} [tabIndicator] - Screen-reader text appended to tabs that contain unsaved changes.
 */

/**
 * Page-level FormTracker behaviour.
 * @typedef {Object} FormTrackerOptions
 * @property {boolean} [guardNavigation=true] - Warn before link navigation, refresh, or closing the page.
 * @property {boolean} [tabIndicators=true] - Mark Bootstrap tabs whose panes contain unsaved changes.
 * @property {FormTrackerText} [text] - Localized text overrides.
 */

/**
 * Tracks unsaved changes across any number of forms or widgets on a page.
 *
 * Widgets register their dirty state regardless of the page they are on; registering has no visible effect
 * until a page opts in with `FormTracker.initialize()`. Once initialized, in-app link clicks show a
 * confirmation dialog while anything is dirty, and refreshing or closing the page shows the browser's own
 * prompt (browsers do not allow custom text for that prompt).
 * @example
 * // Widget
 * FormTracker.register('applicant-info', {
 *     element: '#ApplicantOrganizationInfoForm',
 *     label: l('FormTracker:Section.ApplicantInfo'),
 *     isDirty: () => zoneForm.hasUnsavedChanges()
 * });
 *
 * // Page
 * FormTracker.initialize({ text: { title: l('FormTracker:UnsavedChangesTitle') } });
 * $('#goBack').on('click', () => FormTracker.navigate('/GrantApplicants'));
 */
const FormTracker = (function () {
    'use strict';

    const CHANGED_EVENT = 'unity:formtracker:changed';
    const DIRTY_TAB_CLASS = 'unity-tab-dirty';
    const DIRTY_TAB_TEXT_CLASS = 'unity-tab-dirty-text';
    const IGNORE_ATTRIBUTE = 'data-formtracker-ignore';
    const TAB_TOGGLE_SELECTOR = '[data-bs-toggle="tab"], [data-bs-toggle="pill"]';
    const SAME_WINDOW_TARGETS = new Set(['', '_self', '_top', '_parent']);
    const NON_VALUE_CONTROL_TYPES = new Set(['button', 'submit', 'reset', 'image', 'fieldset', 'output']);
    const REFRESH_DELAY_MS = 150;

    /** @type {Map<string, Object>} */
    const entries = new Map();
    /** @type {Set<Element>} */
    let markedTabs = new Set();
    let guardNavigation = false;
    let showTabIndicators = false;
    /** @type {FormTrackerText} */
    let textOverrides = {};
    let navigationAllowed = false;
    let pendingConfirmation = null;
    let refreshTimeout = null;
    let lastDirtySignature = '';

    /**
     * Registers a dirty-state source, replacing any existing registration with the same key.
     * @param {string} key - Unique key for the source.
     * @param {FormTrackerRegistration} [options] - Tracking options.
     * @returns {void}
     */
    function register(key, options = {}) {
        if (typeof key !== 'string' || key.trim() === '') {
            throw new TypeError('FormTracker.register requires a non-empty string key.');
        }

        const isDirtyProvider = typeof options.isDirty === 'function' ? options.isDirty : null;
        const form = isDirtyProvider ? null : (options.form ?? null);
        const entry = {
            key: key,
            element: options.element ?? options.form ?? null,
            label: typeof options.label === 'string' ? options.label : '',
            isDirty: isDirtyProvider,
            form: form,
            baseline: null,
            dirty: false
        };

        if (form) {
            entry.baseline = takeSnapshot(form);
        }

        entries.set(key, entry);
        scheduleRefresh();
    }

    /**
     * Removes a registration.
     * @param {string} key - Registration key.
     * @returns {void}
     */
    function unregister(key) {
        if (entries.delete(key)) {
            refresh();
        }
    }

    /**
     * Sets the state of a manual registration.
     * @param {string} key - Registration key.
     * @param {boolean} dirty - Whether the source has unsaved changes.
     * @returns {void}
     */
    function setDirty(key, dirty) {
        const entry = entries.get(key);
        if (!entry) {
            return;
        }

        entry.dirty = Boolean(dirty);
        refresh();
    }

    /**
     * Marks a registration as saved: snapshot registrations take a new baseline and manual registrations
     * are cleared. Provider registrations report their own state and are only re-evaluated.
     * @param {string} key - Registration key.
     * @returns {void}
     */
    function markClean(key) {
        const entry = entries.get(key);
        if (!entry) {
            return;
        }

        entry.dirty = false;
        if (entry.form) {
            entry.baseline = takeSnapshot(entry.form);
        }

        refresh();
    }

    /**
     * Checks whether one registration has unsaved changes.
     * @param {string} key - Registration key.
     * @returns {boolean} Whether the registration is dirty.
     */
    function isDirty(key) {
        const entry = entries.get(key);
        return entry ? isEntryDirty(entry) : false;
    }

    /**
     * Checks whether any registration has unsaved changes.
     * @returns {boolean} Whether anything on the page is dirty.
     */
    function anyDirty() {
        for (const entry of entries.values()) {
            if (isEntryDirty(entry)) {
                return true;
            }
        }

        return false;
    }

    /**
     * Lists the registrations that currently have unsaved changes.
     * @returns {{key: string, label: string, element: Element|null}[]} Dirty registrations in registration order.
     */
    function getDirtyEntries() {
        return Array.from(entries.values())
            .filter(isEntryDirty)
            .map((entry) => ({
                key: entry.key,
                label: entry.label,
                element: resolveElement(entry.element)
            }));
    }

    /**
     * Re-evaluates every registration, updates tab indicators, and dispatches
     * `unity:formtracker:changed` on `document` when the set of dirty keys changes.
     * @returns {void}
     */
    function refresh() {
        globalThis.clearTimeout(refreshTimeout);
        refreshTimeout = null;

        const dirtyEntries = getDirtyEntries();
        if (showTabIndicators) {
            updateTabIndicators(dirtyEntries);
        }

        const dirtyKeys = dirtyEntries.map((entry) => entry.key);
        const signature = dirtyKeys.join('\n');
        if (signature !== lastDirtySignature) {
            lastDirtySignature = signature;
            document.dispatchEvent(new CustomEvent(CHANGED_EVENT, { detail: { dirtyKeys: dirtyKeys } }));
        }
    }

    /**
     * Asks the user to confirm discarding unsaved changes. Resolves immediately when nothing is dirty.
     * Concurrent calls share the same dialog.
     * @returns {Promise<boolean>} True when it is safe to continue (nothing dirty, or the user chose to leave).
     */
    function confirmDiscard() {
        if (!anyDirty()) {
            return Promise.resolve(true);
        }

        if (!pendingConfirmation) {
            pendingConfirmation = showConfirmation()
                .catch((error) => {
                    console.warn('FormTracker: unable to show the unsaved-changes dialog.', error);
                    return false;
                })
                .finally(() => {
                    pendingConfirmation = null;
                });
        }

        return pendingConfirmation;
    }

    /**
     * Navigates to a URL after confirming that unsaved changes may be discarded.
     * @param {string} url - Destination URL.
     * @returns {Promise<boolean>} Whether navigation started.
     */
    function navigate(url) {
        return confirmDiscard().then((confirmed) => {
            if (confirmed) {
                allowNextNavigation();
                globalThis.location.assign(url);
            }

            return confirmed;
        });
    }

    /**
     * Suppresses the guard for an intentional navigation, such as a full-page form post or redirect.
     * The guard re-arms on the next user edit or when the page is restored from the back/forward cache.
     * @returns {void}
     */
    function allowNextNavigation() {
        navigationAllowed = true;
    }

    /**
     * Opts the current page in to navigation guarding and tab indicators. Safe to call more than once.
     * @param {FormTrackerOptions} [options] - Page options.
     * @returns {void}
     */
    function initialize(options = {}) {
        guardNavigation = options.guardNavigation !== false;
        showTabIndicators = options.tabIndicators !== false;
        if (options.text) {
            textOverrides = { ...textOverrides, ...options.text };
        }

        if (!showTabIndicators) {
            updateTabIndicators([]);
        }

        refresh();
    }

    function isEntryDirty(entry) {
        if (entry.element) {
            const element = resolveElement(entry.element);
            if (!element?.isConnected) {
                return false;
            }
        }

        try {
            if (entry.isDirty) {
                return Boolean(entry.isDirty());
            }

            if (entry.form) {
                const snapshot = takeSnapshot(entry.form);
                if (entry.baseline === null) {
                    entry.baseline = snapshot;
                    return false;
                }

                return snapshot !== null && snapshot !== entry.baseline;
            }

            return entry.dirty;
        } catch (error) {
            console.warn(`FormTracker: unable to evaluate "${entry.key}".`, error);
            return false;
        }
    }

    function resolveElement(target) {
        if (!target) {
            return null;
        }

        if (typeof target === 'string') {
            try {
                return document.querySelector(target);
            } catch {
                return null;
            }
        }

        if (target.jquery) {
            return target[0] ?? null;
        }

        return target instanceof Element ? target : null;
    }

    function takeSnapshot(target) {
        const root = resolveElement(target);
        if (!root) {
            return null;
        }

        const controls = root.elements
            ? Array.from(root.elements)
            : Array.from(root.querySelectorAll('input, select, textarea'));

        const values = controls
            .filter((control) => control.name && !NON_VALUE_CONTROL_TYPES.has(control.type))
            .map((control) => [control.name, readControlValue(control)]);

        return JSON.stringify(values);
    }

    function readControlValue(control) {
        if (control.type === 'checkbox' || control.type === 'radio') {
            return control.checked;
        }

        if (control.type === 'select-multiple') {
            return Array.from(control.selectedOptions, (option) => option.value);
        }

        return control.value;
    }

    function scheduleRefresh() {
        globalThis.clearTimeout(refreshTimeout);
        refreshTimeout = globalThis.setTimeout(refresh, REFRESH_DELAY_MS);
    }

    function updateTabIndicators(dirtyEntries) {
        const dirtyPanes = new Set();
        dirtyEntries.forEach(({ element }) => {
            let pane = element?.closest('.tab-pane');
            while (pane) {
                dirtyPanes.add(pane);
                pane = pane.parentElement?.closest('.tab-pane');
            }
        });

        const tabsToMark = new Set();
        if (dirtyPanes.size > 0) {
            document.querySelectorAll(TAB_TOGGLE_SELECTOR).forEach((tab) => {
                const pane = getTargetPane(tab);
                if (pane && dirtyPanes.has(pane)) {
                    tabsToMark.add(tab);
                }
            });
        }

        markedTabs.forEach((tab) => {
            if (!tabsToMark.has(tab)) {
                setTabIndicator(tab, false);
            }
        });
        tabsToMark.forEach((tab) => setTabIndicator(tab, true));
        markedTabs = tabsToMark;
    }

    function setTabIndicator(tab, dirty) {
        tab.classList.toggle(DIRTY_TAB_CLASS, dirty);

        let indicatorText = Array.from(tab.children).find((child) => child.classList.contains(DIRTY_TAB_TEXT_CLASS));
        if (dirty && !indicatorText) {
            indicatorText = document.createElement('span');
            indicatorText.className = `visually-hidden ${DIRTY_TAB_TEXT_CLASS}`;
            indicatorText.textContent = ` ${getText().tabIndicator}`;
            tab.appendChild(indicatorText);
        } else if (!dirty && indicatorText) {
            indicatorText.remove();
        }
    }

    function getTargetPane(tab) {
        const ariaControls = tab.getAttribute('aria-controls')?.trim().split(/\s+/)[0];
        if (ariaControls) {
            return document.getElementById(ariaControls);
        }

        const target = tab.dataset.bsTarget || tab.getAttribute('href') || '';
        if (!target.startsWith('#') || target.length < 2) {
            return null;
        }

        try {
            return document.getElementById(decodeURIComponent(target.substring(1)));
        } catch {
            return null;
        }
    }

    function getText() {
        const localize = (key) => globalThis.abp?.localization?.localize?.(key, 'AbpUi') ?? key;
        return {
            title: textOverrides.title ?? localize('AreYouSure'),
            message: textOverrides.message ?? localize('AreYouSureYouWantToCancelEditingWarningMessage'),
            sectionsHeading: textOverrides.sectionsHeading ?? '',
            confirm: textOverrides.confirm ?? localize('Yes'),
            cancel: textOverrides.cancel ?? localize('Cancel'),
            tabIndicator: textOverrides.tabIndicator ?? localize('AreYouSureYouWantToCancelEditingWarningMessage')
        };
    }

    function showConfirmation() {
        const text = getText();
        const labels = [...new Set(getDirtyEntries().map((entry) => entry.label).filter(Boolean))];

        if (typeof globalThis.Swal?.fire !== 'function') {
            return Promise.resolve(globalThis.confirm(text.message));
        }

        return globalThis.Swal.fire({
            title: text.title,
            html: buildMessageHtml(text, labels),
            icon: 'warning',
            showCancelButton: true,
            confirmButtonText: text.confirm,
            cancelButtonText: text.cancel,
            focusCancel: true,
            customClass: {
                confirmButton: 'btn btn-danger',
                cancelButton: 'btn btn-secondary'
            }
        }).then((result) => result.isConfirmed === true);
    }

    function buildMessageHtml(text, labels) {
        let html = `<p>${escapeHtml(text.message)}</p>`;
        if (labels.length > 0) {
            if (text.sectionsHeading) {
                html += `<p class="mb-1">${escapeHtml(text.sectionsHeading)}</p>`;
            }

            const labelItems = labels
                .map((label) => `<li>${escapeHtml(label)}</li>`)
                .join('');
            html += `<ul class="d-inline-block text-start mb-0">${labelItems}</ul>`;
        }

        return html;
    }

    function escapeHtml(value) {
        const element = document.createElement('div');
        element.textContent = value ?? '';
        return element.innerHTML;
    }

    function isNavigatingLink(link) {
        if (
            link.hasAttribute('download') ||
            link.dataset.bsToggle !== undefined ||
            link.closest(`[${IGNORE_ATTRIBUTE}]`)
        ) {
            return false;
        }

        const target = (link.getAttribute('target') || '').trim().toLowerCase();
        const href = (link.getAttribute('href') || '').trim();
        if (!SAME_WINDOW_TARGETS.has(target) || href === '' || href.startsWith('#')) {
            return false;
        }

        try {
            const url = new URL(link.href, globalThis.location.href);
            if (url.protocol !== 'http:' && url.protocol !== 'https:') {
                return false;
            }

            const current = new URL(globalThis.location.href);
            const isSameDocument = url.origin === current.origin &&
                url.pathname === current.pathname &&
                url.search === current.search;
            return !(isSameDocument && url.hash);
        } catch {
            return false;
        }
    }

    function handleDocumentClick(event) {
        if (!guardNavigation || navigationAllowed || event.defaultPrevented) {
            return;
        }

        if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
            return;
        }

        const link = event.target instanceof Element ? event.target.closest('a[href]') : null;
        if (!link || !isNavigatingLink(link) || !anyDirty()) {
            return;
        }

        // Stop the click before other capture-phase listeners (such as TabUtils' logout cleanup) react to it.
        event.preventDefault();
        event.stopImmediatePropagation();

        confirmDiscard().then((confirmed) => {
            if (!confirmed) {
                return;
            }

            allowNextNavigation();
            if (link.isConnected) {
                link.click();
            } else {
                globalThis.location.assign(link.href);
            }
        }, () => {});
    }

    function handleBeforeUnload(event) {
        if (!guardNavigation || navigationAllowed || !anyDirty()) {
            return undefined;
        }

        event.preventDefault();
        // Older browsers only show the prompt when returnValue is set.
        event.returnValue = '';
        return '';
    }

    function handleUserEdit() {
        navigationAllowed = false;
        if (entries.size > 0) {
            scheduleRefresh();
        }
    }

    function handlePageShow(event) {
        if (event.persisted) {
            navigationAllowed = false;
            refresh();
        }
    }

    document.addEventListener('click', handleDocumentClick, true);
    document.addEventListener('input', handleUserEdit, true);
    document.addEventListener('change', handleUserEdit, true);
    globalThis.addEventListener('beforeunload', handleBeforeUnload);
    globalThis.addEventListener('pageshow', handlePageShow);

    // Public API
    return {
        events: Object.freeze({ changed: CHANGED_EVENT }),
        register: register,
        unregister: unregister,
        setDirty: setDirty,
        markClean: markClean,
        isDirty: isDirty,
        anyDirty: anyDirty,
        getDirtyEntries: getDirtyEntries,
        refresh: refresh,
        confirmDiscard: confirmDiscard,
        navigate: navigate,
        allowNextNavigation: allowNextNavigation,
        initialize: initialize
    };
})();
