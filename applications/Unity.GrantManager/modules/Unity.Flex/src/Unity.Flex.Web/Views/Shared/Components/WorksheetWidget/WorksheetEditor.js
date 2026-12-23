/**
 * Cut, copy, paste, undo and redo for the worksheet builder.
 *
 * Every edit in the builder is saved straight away, so undo and redo send an earlier snapshot of the
 * worksheet back to the server. The history is kept in memory only and is gone after a page refresh.
 * The clipboard is in localStorage, so it works across worksheets and browser tabs.
 */
(function ($) {
    const CLIPBOARD_KEY = 'unity.flex.worksheetClipboard';
    const CONFLICT_CODE = 'Flex:Errors:WorksheetSnapshotConflict';
    const MAX_HISTORY = 30;
    const MENU_ID = 'worksheet-context-menu';
    const MENU_PADDING = 8;
    const ITEM_SELECTOR = '#worksheet-accordion .section-item, #worksheet-accordion .custom-field-row';
    const ItemType = { field: 0, section: 1 };

    const l = abp.localization.getResource('Flex');
    const text = (key, ...args) => l(`Worksheet:Editor:${key}`, ...args);
    const isMac = /mac/i.test(navigator.userAgentData?.platform ?? navigator.platform ?? '');

    // Toasts render their message as HTML, and these messages contain labels typed by users.
    const notify = (kind, message) => abp.notify[kind]($('<div>').text(message).html());

    // worksheetId -> { undo: [{ label, snapshot }], redo: [...], current: snapshot after our last edit }
    const histories = new Map();
    let pendingEdit = null;
    let queue = Promise.resolve();
    let runningCount = 0;
    let selectedId = null;
    let menuItemElement = null;

    const worksheetApi = () => unity.flex.worksheets.worksheet;

    // --- History ---

    function getHistory(worksheetId) {
        if (!histories.has(worksheetId)) {
            histories.set(worksheetId, { undo: [], redo: [], current: null });
        }
        return histories.get(worksheetId);
    }

    function forget(worksheetId) {
        histories.delete(worksheetId);
        updateButtons();
    }

    // Runs edits one after the other, so each one sees the result of the one before it.
    function enqueue(work) {
        runningCount++;
        updateButtons();

        const result = queue.then(work).finally(() => {
            runningCount--;
            updateButtons();
        });
        queue = result.catch(() => { /* the caller handles the error; the next edit still has to run */ });
        return result;
    }

    async function record(worksheetId, label, before) {
        try {
            const after = await worksheetApi().getSnapshot(worksheetId);

            if (after.hash === before.hash) {
                return;
            }

            const history = getHistory(worksheetId);

            if (history.current && history.current.hash !== before.hash) {
                if (history.undo.length > 0) {
                    notify('info', text('HistoryReset'));
                }
                history.undo = [];
            }

            history.undo.push({ label: label, snapshot: before });
            history.undo = history.undo.slice(-MAX_HISTORY);
            history.redo = [];
            history.current = after;
        } catch (error) {
            console.warn('Could not record the edit for undo:', error);
            histories.delete(worksheetId);
            notify('warn', text('HistoryUnavailable'));
        }
    }

    /**
     * Saves an edit and makes it undoable.
     */
    function runEdit(worksheetId, label, action) {
        return enqueue(async () => {
            const before = await worksheetApi().getSnapshot(worksheetId);
            const result = await action();
            await record(worksheetId, label, before);
            return result;
        });
    }

    /**
     * For edits saved by a modal: call beginEdit when it opens and commitEdit when it has saved.
     */
    function beginEdit(worksheetId) {
        const before = enqueue(() => worksheetApi().getSnapshot(worksheetId));
        before.catch(error => console.warn('Could not read the worksheet for undo:', error));
        pendingEdit = { worksheetId: worksheetId, before: before };
    }

    function commitEdit(worksheetId, label) {
        const edit = pendingEdit;
        pendingEdit = null;

        if (edit?.worksheetId !== worksheetId) {
            forget(worksheetId);
            return;
        }

        enqueue(async () => record(worksheetId, label, await edit.before))
            .catch(() => forget(worksheetId));
    }

    function step(worksheetId, from, to, messageKey) {
        return enqueue(async () => {
            const history = getHistory(worksheetId);
            const entry = history[from].at(-1);

            if (!entry) {
                return;
            }

            try {
                await worksheetApi().restore(worksheetId, {
                    snapshot: entry.snapshot,
                    expectedHash: history.current.hash
                });
            } catch (error) {
                // ABP has already shown the error.
                console.warn('Undo or redo failed:', error);
                if (error?.code === CONFLICT_CODE) {
                    histories.delete(worksheetId);
                    refreshWorksheet(worksheetId);
                }
                return;
            }

            history[from].pop();
            history[to].push({ label: entry.label, snapshot: history.current });
            history.current = entry.snapshot;
            refreshWorksheet(worksheetId);
            notify('success', text(messageKey, entry.label));
        });
    }

    const undo = worksheetId => step(worksheetId, 'undo', 'redo', 'Undone');
    const redo = worksheetId => step(worksheetId, 'redo', 'undo', 'Redone');

    function refreshWorksheet(worksheetId) {
        PubSub.publish('refresh_worksheet', { worksheetId: worksheetId });
    }

    // --- Clipboard ---

    function readClipboard() {
        try {
            const clipboard = JSON.parse(localStorage.getItem(CLIPBOARD_KEY));
            return clipboard?.tenantId === getTenantId() ? clipboard : null;
        } catch (error) {
            console.warn('Could not read the worksheet clipboard:', error);
            return null;
        }
    }

    function getTenantId() {
        return abp.currentTenant?.id ?? null;
    }

    function writeClipboard(item, isCut) {
        localStorage.setItem(CLIPBOARD_KEY, JSON.stringify({
            tenantId: getTenantId(),
            worksheetId: item.worksheetId,
            type: item.type,
            sourceId: item.id,
            label: item.label,
            isCut: isCut
        }));
        updateClipboardState();
        notify('info', text(isCut ? 'CutReady' : 'Copied', item.label));
    }

    function clearClipboard() {
        localStorage.removeItem(CLIPBOARD_KEY);
        updateClipboardState();
    }

    function copyItem(item) {
        writeClipboard(item, false);
    }

    function cutItem(item) {
        if (!item.isEditable) {
            notify('warn', text('NotEditable'));
            return;
        }
        writeClipboard(item, true);
    }

    /**
     * Works out where the clipboard goes when pasting on the given item. Null when it does not fit there.
     */
    function getPasteTarget(clipboard, item) {
        if (!clipboard || !item?.isEditable) {
            return null;
        }
        if (clipboard.type === ItemType.field) {
            return {
                worksheetId: item.worksheetId,
                targetSectionId: item.sectionId,
                afterItemId: item.type === ItemType.field ? item.id : null
            };
        }
        return item.type === ItemType.section
            ? { worksheetId: item.worksheetId, targetSectionId: null, afterItemId: item.id }
            : null;
    }

    async function paste(clipboard, target) {
        const input = {
            itemType: clipboard.type,
            sourceId: clipboard.sourceId,
            isCut: clipboard.isCut,
            targetSectionId: target.targetSectionId,
            afterItemId: target.afterItemId
        };
        const movesFromOther = clipboard.isCut && clipboard.worksheetId !== target.worksheetId;

        try {
            const result = await enqueue(async () => {
                const sourceBefore = movesFromOther ? await worksheetApi().getSnapshot(clipboard.worksheetId) : null;
                const before = await worksheetApi().getSnapshot(target.worksheetId);
                const pasted = await worksheetApi().paste(target.worksheetId, input);

                await record(target.worksheetId, text('Action:Paste', clipboard.label), before);
                if (sourceBefore) {
                    await record(clipboard.worksheetId, text('Action:MoveToOther', clipboard.label), sourceBefore);
                }
                return pasted;
            });

            selectedId = result.itemId;
            if (clipboard.isCut) {
                clearClipboard();
            }
            if (movesFromOther) {
                refreshWorksheet(clipboard.worksheetId);
            }
            refreshWorksheet(target.worksheetId);
            notify('success', text('Pasted', clipboard.label));
        } catch (error) {
            // ABP has already shown the error.
            console.warn('Paste failed:', error);
        }
    }

    function pasteOnItem(item) {
        const clipboard = readClipboard();
        const target = getPasteTarget(clipboard, item);

        if (target) {
            paste(clipboard, target);
        }
    }

    function pasteSectionLast(worksheetId) {
        const clipboard = readClipboard();

        if (clipboard?.type === ItemType.section) {
            paste(clipboard, { worksheetId: worksheetId, targetSectionId: null, afterItemId: null });
        }
    }

    // --- Items on the page ---

    function describeItem(element) {
        if (!element) {
            return null;
        }

        const wrapper = element.closest('.sections-wrapper-outer');
        const isSection = element.classList.contains('section-item');

        return {
            element: element,
            type: isSection ? ItemType.section : ItemType.field,
            id: element.dataset.id,
            label: element.dataset.label,
            worksheetId: wrapper.dataset.worksheetId,
            // Read from the list the row is in: its own data attribute is out of date after a drag.
            sectionId: isSection ? element.dataset.id : element.closest('.custom-fields-wrapper').dataset.sectionId,
            isEditable: wrapper.dataset.isEditable === 'true'
        };
    }

    function getOpenWorksheet() {
        return $('#worksheet-accordion .accordion-collapse.show:visible').first();
    }

    function getSelectedItem() {
        const element = getOpenWorksheet().find('.worksheet-item-selected').get(0);
        return describeItem(element);
    }

    function select(element) {
        selectedId = element.dataset.id;
        updateSelection();
    }

    function updateSelection() {
        $(ITEM_SELECTOR).each(function () {
            this.classList.toggle('worksheet-item-selected', this.dataset.id === selectedId);
        });
    }

    function updateClipboardState() {
        const clipboard = readClipboard();

        $(ITEM_SELECTOR).each(function () {
            const isCut = clipboard?.isCut === true && this.dataset.id === clipboard.sourceId;
            const row = this.classList.contains('section-item') ? this.closest('.sections-wrapper-inner') : this;
            row.classList.toggle('worksheet-item-cut', isCut);
        });
        $('.paste-worksheet-section-btn').prop('disabled', clipboard?.type !== ItemType.section);
    }

    function updateButtons() {
        const update = (selector, stack, buttonKey, actionKey) => {
            $(selector).each(function () {
                const entry = histories.get(this.dataset.worksheetId)?.[stack].at(-1);
                this.disabled = !entry || runningCount > 0;
                this.title = entry ? text(actionKey, entry.label) : text(buttonKey);
            });
        };

        update('.undo-worksheet-btn', 'undo', 'Undo', 'UndoAction');
        update('.redo-worksheet-btn', 'redo', 'Redo', 'RedoAction');
    }

    function updateAll() {
        updateSelection();
        updateClipboardState();
        updateButtons();
    }

    // --- Menu ---

    function getMenuEntries(item) {
        const copy = { label: text('Copy'), icon: 'fa-regular fa-copy', shortcut: 'C', run: () => copyItem(item) };

        if (!item.isEditable) {
            return [copy];
        }

        const clipboard = readClipboard();
        const canPaste = getPasteTarget(clipboard, item) !== null;
        const pasteEntry = (key, type) => ({
            label: text(key),
            icon: 'fa-regular fa-paste',
            shortcut: 'V',
            disabled: !canPaste || clipboard.type !== type,
            run: () => pasteOnItem(item)
        });
        const cut = { label: text('Cut'), icon: 'fa-solid fa-scissors', shortcut: 'X', run: () => cutItem(item) };

        return item.type === ItemType.field
            ? [cut, copy, pasteEntry('PasteBelow', ItemType.field)]
            : [cut, copy, pasteEntry('PasteFieldIntoSection', ItemType.field), pasteEntry('PasteSectionBelow', ItemType.section)];
    }

    function buildMenuEntry(entry) {
        const shortcut = isMac ? `\u2318${entry.shortcut}` : `Ctrl+${entry.shortcut}`;

        return $('<li class="dt-context-menu-item" role="none"></li>').append(
            $('<button type="button" class="dt-context-menu-link" role="menuitem" tabindex="-1"></button>')
                .attr('aria-disabled', entry.disabled ? 'true' : 'false')
                .append($('<i class="dt-context-menu-icon" aria-hidden="true"></i>').addClass(entry.icon))
                .append($('<span></span>').text(entry.label))
                .append($('<span class="worksheet-context-menu-shortcut" aria-hidden="true"></span>').text(shortcut))
                .on('click', () => {
                    if (!entry.disabled) {
                        closeMenu(true);
                        entry.run();
                    }
                })
        );
    }

    function openMenu(element, x, y) {
        closeMenu(false);
        select(element);
        menuItemElement = element;

        const $menu = $(`<ul id="${MENU_ID}" role="menu"></ul>`)
            .append(getMenuEntries(describeItem(element)).map(buildMenuEntry))
            .on('keydown', onMenuKeydown)
            .on('contextmenu', event => event.preventDefault())
            .appendTo(document.body)
            .show();

        const clamp = (position, size, available) =>
            Math.max(MENU_PADDING, Math.min(position, available - size - MENU_PADDING));
        $menu.css({
            left: clamp(x, $menu.outerWidth(), globalThis.innerWidth),
            top: clamp(y, $menu.outerHeight(), globalThis.innerHeight)
        });
        $menu.find('button').first().trigger('focus');
    }

    function closeMenu(returnFocus) {
        const $menu = $(`#${MENU_ID}`);

        if ($menu.length === 0) {
            return;
        }

        $menu.remove();
        if (returnFocus) {
            menuItemElement?.focus();
        }
        menuItemElement = null;
    }

    function onMenuKeydown(event) {
        const $entries = $(`#${MENU_ID} button`);
        const index = $entries.index(document.activeElement);
        const targets = {
            ArrowDown: (index + 1) % $entries.length,
            ArrowUp: (index - 1 + $entries.length) % $entries.length,
            Home: 0,
            End: $entries.length - 1
        };

        if (event.key in targets) {
            event.preventDefault();
            $entries.eq(targets[event.key]).trigger('focus');
        } else if (event.key === 'Escape' || event.key === 'Tab') {
            event.preventDefault();
            event.stopPropagation();
            closeMenu(true);
        }
    }

    // --- Keyboard ---

    // Leaves the shortcuts alone while the user is typing, has a dialog open or is on another section of the page.
    function shortcutsApply(event) {
        const isTyping = event.target instanceof Element
            && event.target.closest('input, textarea, select, [contenteditable="true"]') !== null;

        return !event.defaultPrevented
            && !isTyping
            && $('.modal.show, .swal2-container').length === 0
            && getOpenWorksheet().length > 0;
    }

    function hasSelectedText() {
        return globalThis.getSelection()?.toString().length > 0;
    }

    function onCopyOrCut(event) {
        const item = getSelectedItem();

        if (!item || !shortcutsApply(event) || hasSelectedText()) {
            return;
        }

        closeMenu(true);
        if (event.type === 'cut') {
            cutItem(item);
        } else {
            copyItem(item);
        }
    }

    function onPaste(event) {
        const clipboard = readClipboard();

        if (!clipboard || !shortcutsApply(event)) {
            return;
        }

        event.preventDefault();
        closeMenu(true);

        const $openWorksheet = getOpenWorksheet();
        const wrapper = $openWorksheet.find('.sections-wrapper-outer').get(0);

        if (wrapper?.dataset.isEditable !== 'true') {
            notify('warn', text('NotEditable'));
            return;
        }

        const item = getSelectedItem();

        if (!item && clipboard.type === ItemType.section) {
            pasteSectionLast(wrapper.dataset.worksheetId);
        } else if (getPasteTarget(clipboard, item)) {
            pasteOnItem(item);
        } else {
            notify('info', text(clipboard.type === ItemType.section ? 'SelectSectionToPaste' : 'SelectPasteTarget'));
        }
    }

    function onKeydown(event) {
        if (!shortcutsApply(event)) {
            return;
        }

        if (event.key === 'Escape') {
            if (readClipboard()?.isCut) {
                clearClipboard();
            }
            return;
        }

        if (!(event.ctrlKey || event.metaKey) || event.altKey) {
            return;
        }

        const key = event.key.toLowerCase();
        const isRedo = (key === 'z' && event.shiftKey) || (key === 'y' && !event.shiftKey);

        if (key !== 'z' && !isRedo) {
            return;
        }

        const wrapper = getOpenWorksheet().find('.sections-wrapper-outer').get(0);
        const worksheetId = wrapper?.dataset.worksheetId;

        event.preventDefault();
        if (runningCount > 0 || wrapper?.dataset.isEditable !== 'true') {
            return;
        }
        if (isRedo) {
            redo(worksheetId);
        } else {
            undo(worksheetId);
        }
    }

    // --- Wiring. The rows are re-rendered after every edit, so the handlers sit on the document. ---

    $(document)
        .on('click', '.undo-worksheet-btn', event => undo(event.currentTarget.dataset.worksheetId))
        .on('click', '.redo-worksheet-btn', event => redo(event.currentTarget.dataset.worksheetId))
        .on('click', '.paste-worksheet-section-btn', event => pasteSectionLast(event.currentTarget.dataset.worksheetId))
        .on('click focusin', ITEM_SELECTOR, event => select(event.currentTarget))
        .on('click', '.worksheet-item-menu-btn', event => {
            const bounds = event.currentTarget.getBoundingClientRect();
            openMenu(event.currentTarget.closest('.section-item, .custom-field-row'), bounds.left, bounds.bottom);
        })
        .on('contextmenu', ITEM_SELECTOR, event => {
            event.preventDefault();
            // The keyboard menu key reports no position, so open the menu on the row instead.
            const bounds = event.currentTarget.getBoundingClientRect();
            const hasPosition = event.clientX > 0 || event.clientY > 0;
            openMenu(event.currentTarget,
                hasPosition ? event.clientX : bounds.left,
                hasPosition ? event.clientY : bounds.bottom);
        })
        .on('mousedown', event => {
            if (!event.target.closest(`#${MENU_ID}`)) {
                closeMenu(false);
            }
        });

    document.addEventListener('copy', onCopyOrCut);
    document.addEventListener('cut', onCopyOrCut);
    document.addEventListener('paste', onPaste);
    document.addEventListener('keydown', onKeydown);
    document.addEventListener('scroll', () => closeMenu(false), true);
    globalThis.addEventListener('resize', () => closeMenu(false));
    globalThis.addEventListener('storage', event => {
        if (event.key === CLIPBOARD_KEY) {
            updateClipboardState();
        }
    });

    PubSub.subscribe('worksheet_refreshed', updateAll);
    PubSub.subscribe('worksheet_list_refreshed', updateAll);
    $(updateAll);

    abp.flex = abp.flex || {};
    abp.flex.worksheetEditor = {
        runEdit: runEdit,
        beginEdit: beginEdit,
        commitEdit: commitEdit,
        forget: forget
    };
})(jQuery);
