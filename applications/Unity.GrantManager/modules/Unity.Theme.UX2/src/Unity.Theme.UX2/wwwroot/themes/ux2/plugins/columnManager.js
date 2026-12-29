/*!
 * Column manager button for Buttons and DataTables.
 *
 * Opens a "Personalize List Columns" dialog with two lists:
 *  - Available: columns not displayed, always in alphabetical order (with a search filter),
 *  - Selected:  columns displayed, in their table order.
 * Columns move between the lists with the > / < buttons, by double-click, by keyboard (Enter)
 * or by dragging (SortableJS, same setup as worksheet/scoresheet configuration). The Selected
 * list is reordered with the up / down buttons, Alt+Arrow keys or drag. A "Columns Preview"
 * shows the resulting header order as you go.
 *
 * Nothing is applied to the table until Save. Cancel / Esc / close discards all changes.
 * Saving uses the standard column().visible() and colReorder.order() APIs, so existing
 * column-visibility listeners and stateSave keep working unchanged.
 *
 * Usage:
 * buttons: [
 *     {
 *         extend: 'colManager',
 *         text: 'Columns',
 *         columns: ':not(.notexport)',
 *         i18n: { title: 'Personalize List Columns', ... }   // optional, see DEFAULT_TEXT
 *     }
 * ]
 *
 * Requires Bootstrap 5 (bootstrap.Modal). SortableJS is optional: without it,
 * the buttons, double-click and keyboard still work.
 */
(function ($) {
    const DEFAULT_TEXT = {
        title: 'Personalize List Columns',
        instructions: 'Select columns, then use the arrow buttons to add, remove or reorder them. You can also drag columns, or double-click a column to move it to the other list.',
        keyboardHelp: 'Use the up and down arrow keys to move through the list, Shift plus an arrow key to extend the selection, Space to select or deselect, and Enter to move the selected columns to the other list. In the Selected list, use Alt plus the up or down arrow key to reorder.',
        availableHeading: 'Available',
        selectedHeading: 'Selected',
        searchPlaceholder: 'Search available columns',
        displayedCount: '{0} of {1} columns displayed',
        noMatches: 'No columns match your search.',
        noneSelected: 'Add at least one column to display.',
        add: 'Add selected columns',
        remove: 'Remove selected columns',
        moveUp: 'Move selected columns up',
        moveDown: 'Move selected columns down',
        addedAnnouncement: '{0} column(s) added',
        removedAnnouncement: '{0} column(s) removed',
        movedAnnouncement: '{0} moved to position {1} of {2}',
        previewHeading: 'Columns Preview',
        cancel: 'Cancel',
        save: 'Save',
        close: 'Close'
    };

    let instanceCounter = 0;

    function format(template, ...args) {
        return template.replaceAll(/\{(\d+)\}/g, (m, i) => (args[i] ?? m));
    }

    function byTitle(a, b) {
        return a.toLowerCase().localeCompare(b.toLowerCase());
    }

    function canReorder(dt) {
        return !!dt.init().colReorder && typeof dt.colReorder?.order === 'function';
    }

    function toOriginal(dt, currentIdx) {
        return canReorder(dt) ? dt.colReorder.transpose(currentIdx, 'toOriginal') : currentIdx;
    }

    function toCurrent(dt, originalIdx) {
        return canReorder(dt) ? dt.colReorder.transpose(originalIdx, 'toCurrent') : originalIdx;
    }

    /**
     * Snapshot of the manageable columns: displayed ones in table order, hidden ones A-Z.
     */
    function readColumns(dt, conf) {
        const cols = dt.columns(conf.columns).indexes().toArray().map(function (idx) {
            let title = dt.column(idx).cleanTitle();
            title = conf.columnText?.(dt, idx, title) || title;
            return { original: toOriginal(dt, idx), current: idx, title: title, visible: dt.column(idx).visible() };
        });
        return {
            selected: cols.filter(c => c.visible).sort((a, b) => a.current - b.current),
            available: cols.filter(c => !c.visible).sort((a, b) => byTitle(a.title, b.title))
        };
    }

    function buildModal(id, text, reorderable) {
        const $modal = $(`
<div class="modal fade unity-col-manager" tabindex="-1" role="dialog" aria-hidden="true">
  <div class="modal-dialog modal-lg modal-dialog-scrollable" role="document">
    <div class="modal-content">
      <div class="modal-header">
        <h5 class="modal-title"></h5>
        <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
      </div>
      <div class="modal-body">
        <div class="form-text ucm-instructions mb-3"></div>
        <p class="ucm-keyboard-help visually-hidden"></p>
        <div class="ucm-dual">
          <div class="ucm-pane">
            <div class="form-label unt-form-label ucm-pane-heading"></div>
            <div class="ucm-pane-toolbar">
              <input type="search" class="form-control ucm-search" autocomplete="off" />
            </div>
            <ul class="ucm-list ucm-available" role="listbox" aria-multiselectable="true" tabindex="0"></ul>
            <div class="form-text ucm-no-matches d-none"></div>
          </div>
          <div class="ucm-buttons">
            <button type="button" class="btn btn-secondary ucm-add"><i class="fa-solid fa-chevron-right" aria-hidden="true"></i></button>
            <button type="button" class="btn btn-secondary ucm-remove"><i class="fa-solid fa-chevron-left" aria-hidden="true"></i></button>
          </div>
          <div class="ucm-pane">
            <div class="form-label unt-form-label ucm-pane-heading"></div>
            <div class="ucm-pane-toolbar">
              <span class="form-text ucm-count mt-0"></span>
            </div>
            <ul class="ucm-list ucm-selected" role="listbox" aria-multiselectable="true" tabindex="0"></ul>
          </div>
          <div class="ucm-buttons ucm-order-buttons">
            <button type="button" class="btn btn-secondary ucm-up"><i class="fa-solid fa-chevron-up" aria-hidden="true"></i></button>
            <button type="button" class="btn btn-secondary ucm-down"><i class="fa-solid fa-chevron-down" aria-hidden="true"></i></button>
          </div>
        </div>
        <div class="alert alert-warning ucm-none-selected mt-3 mb-0 d-none" role="alert">
          <i class="fa-solid fa-triangle-exclamation" aria-hidden="true"></i> <span class="ucm-none-selected-text"></span>
        </div>
        <div class="ucm-preview-section mt-3">
          <div class="form-label unt-form-label ucm-pane-heading"></div>
          <div class="ucm-preview-wrapper">
            <table class="ucm-preview" aria-hidden="true">
              <thead><tr></tr></thead>
              <tbody></tbody>
            </table>
          </div>
        </div>
        <div class="visually-hidden ucm-live" aria-live="polite" aria-atomic="true"></div>
      </div>
      <div class="modal-footer">
        <button type="button" class="btn btn-primary ucm-save"></button>
        <button type="button" class="btn btn-secondary ucm-cancel" data-bs-dismiss="modal"></button>
      </div>
    </div>
  </div>
</div>`);

        const ids = {
            title: `${id}-title`, instructions: `${id}-instructions`, keyboard: `${id}-keyboard`,
            available: `${id}-available-label`, selected: `${id}-selected-label`
        };
        const $headings = $modal.find('.ucm-pane-heading');
        $modal.attr({ id: id, 'aria-labelledby': ids.title, 'aria-describedby': ids.instructions });
        $modal.find('.modal-title').attr('id', ids.title).text(text.title);
        $modal.find('.btn-close').attr('aria-label', text.close);
        $modal.find('.ucm-instructions').attr('id', ids.instructions).text(text.instructions);
        $modal.find('.ucm-keyboard-help').attr('id', ids.keyboard).text(text.keyboardHelp);
        $headings.eq(0).attr('id', ids.available).text(text.availableHeading);
        $headings.eq(1).attr('id', ids.selected).text(text.selectedHeading);
        $headings.eq(2).text(text.previewHeading);
        $modal.find('.ucm-available').attr({ 'aria-labelledby': ids.available, 'aria-describedby': ids.keyboard });
        $modal.find('.ucm-selected').attr({ 'aria-labelledby': ids.selected, 'aria-describedby': ids.keyboard });
        $modal.find('.ucm-search').attr({ placeholder: text.searchPlaceholder, 'aria-label': text.searchPlaceholder });
        $modal.find('.ucm-no-matches').text(text.noMatches);
        $modal.find('.ucm-none-selected-text').text(text.noneSelected);
        [['.ucm-add', text.add], ['.ucm-remove', text.remove], ['.ucm-up', text.moveUp], ['.ucm-down', text.moveDown]]
            .forEach(([sel, label]) => $modal.find(sel).attr({ 'aria-label': label, title: label }));
        $modal.find('.ucm-cancel').text(text.cancel);
        $modal.find('.ucm-save').text(text.save);
        if (!reorderable) {
            $modal.find('.ucm-order-buttons').addClass('d-none');
        }
        return $modal;
    }

    function buildItem(col, id) {
        return $('<li class="ucm-item" role="option" aria-selected="false"></li>')
            .attr({ id: `${id}-col-${col.original}`, 'data-original': col.original })
            .data('title', col.title)
            .append('<i class="fa-solid fa-grip-lines ucm-grip" aria-hidden="true"></i>')
            .append($('<span class="ucm-label"></span>').text(col.title));
    }

    function open(dt, conf, triggerNode) {
        const text = $.extend({}, DEFAULT_TEXT, conf.i18n);
        const reorderable = canReorder(dt);
        const id = `unity-col-manager-${++instanceCounter}`;
        const columns = readColumns(dt, conf);
        const total = columns.selected.length + columns.available.length;

        const $modal = buildModal(id, text, reorderable);
        const $available = $modal.find('.ucm-available');
        const $selected = $modal.find('.ucm-selected');
        const $search = $modal.find('.ucm-search');
        const $save = $modal.find('.ucm-save');
        const $live = $modal.find('.ucm-live');

        columns.available.forEach(col => $available.append(buildItem(col, id)));
        columns.selected.forEach(col => $selected.append(buildItem(col, id)));

        // ---- list helpers -------------------------------------------------
        const other = $list => ($list.is($available) ? $selected : $available);
        const visibleItems = $list => $list.children('.ucm-item:not(.d-none)');
        const chosen = $list => $list.children('.ucm-item[aria-selected="true"]');

        function setChosen($item, on) {
            $item.attr('aria-selected', on ? 'true' : 'false');
        }

        function clearChosen($list) {
            setChosen($list.children('.ucm-item'), false);
        }

        function setActive($list, $item) {
            $list.children('.ucm-item').removeClass('ucm-active');
            if ($item?.length) {
                $item.addClass('ucm-active');
                $list.attr('aria-activedescendant', $item.attr('id'));
                $item[0].scrollIntoView?.({ block: 'nearest' });
            } else {
                $list.removeAttr('aria-activedescendant');
            }
        }

        function activeItem($list) {
            const $a = $list.children('.ucm-item.ucm-active:not(.d-none)');
            return $a.length ? $a : visibleItems($list).first();
        }

        /** Click / keyboard selection with Ctrl (toggle) and Shift (range) semantics. */
        function choose($list, $item, mode) {
            const $items = visibleItems($list);
            if (mode === 'toggle') {
                setChosen($item, $item.attr('aria-selected') !== 'true');
                $list.data('anchor', $item.attr('id'));
            } else if (mode === 'range') {
                const $anchor = $items.filter(`#${$list.data('anchor')}`);
                const from = $anchor.length ? $items.index($anchor) : 0;
                const to = $items.index($item);
                clearChosen($list);
                setChosen($items.slice(Math.min(from, to), Math.max(from, to) + 1), true);
            } else {
                clearChosen($list);
                setChosen($item, true);
                $list.data('anchor', $item.attr('id'));
            }
            clearChosen(other($list));
            setActive($list, $item);
            refresh();
        }

        function sortAvailable() {
            const sorted = $available.children('.ucm-item').get()
                .sort((a, b) => byTitle($(a).data('title'), $(b).data('title')));
            $available.append(sorted);
        }

        function applySearch() {
            const term = $search.val().trim().toLowerCase();
            let matches = 0;
            $available.children('.ucm-item').each(function () {
                const match = !term || String($(this).data('title')).toLowerCase().includes(term);
                $(this).toggleClass('d-none', !match);
                if (!match) setChosen($(this), false);
                if (match) matches++;
            });
            $modal.find('.ucm-no-matches').toggleClass('d-none', matches > 0 || $available.children().length === 0);
        }

        // ---- actions --------------------------------------------------------
        function transfer($from) {
            const $items = chosen($from);
            if (!$items.length) return;
            const $to = other($from);
            clearChosen($to);
            $items.appendTo($to);
            if ($to.is($available)) {
                sortAvailable();
                applySearch();
            }
            setActive($from, visibleItems($from).first());
            setActive($to, $items.first());
            $to.data('anchor', $items.first().attr('id'));
            $live.text(format($to.is($selected) ? text.addedAnnouncement : text.removedAnnouncement, $items.length));
            refresh();
        }

        function reorder(direction) {
            const $items = chosen($selected);
            if (!reorderable || !$items.length) return;
            const list = direction < 0 ? $items.get() : $items.get().reverse();
            list.forEach(function (el) {
                const $el = $(el);
                const $n = direction < 0 ? $el.prev() : $el.next();
                if (!$n.length || $n.attr('aria-selected') === 'true') return;
                if (direction < 0) {
                    $el.insertBefore($n);
                } else {
                    $el.insertAfter($n);
                }
            });
            const $first = $items.first();
            $live.text(format(text.movedAnnouncement, $first.data('title'), $first.index() + 1, $selected.children().length));
            refresh();
        }

        function renderPreview() {
            const $shown = $selected.children('.ucm-item');
            const $headRow = $modal.find('.ucm-preview thead tr').empty();
            const $body = $modal.find('.ucm-preview tbody').empty();
            $shown.each(function () {
                $('<th scope="col"></th>').text($(this).data('title')).appendTo($headRow);
            });
            for (let r = 0; r < 2; r++) {
                const $tr = $('<tr></tr>');
                $shown.each(() => $tr.append('<td><span class="ucm-placeholder"></span></td>'));
                $body.append($tr);
            }
            $modal.find('.ucm-preview-section').toggleClass('d-none', $shown.length === 0);
        }

        function refresh() {
            const selectedCount = $selected.children('.ucm-item').length;
            const $chosenSelected = chosen($selected);
            const selectedEls = $selected.children('.ucm-item').get();
            const firstIdx = selectedEls.indexOf($chosenSelected.get(0));
            const lastIdx = selectedEls.indexOf($chosenSelected.get(-1));

            $modal.find('.ucm-add').prop('disabled', chosen($available).length === 0);
            $modal.find('.ucm-remove').prop('disabled', $chosenSelected.length === 0);
            // Up/down are disabled when the selection is already a block at the top/bottom
            $modal.find('.ucm-up').prop('disabled', !$chosenSelected.length || lastIdx === $chosenSelected.length - 1);
            $modal.find('.ucm-down').prop('disabled', !$chosenSelected.length || firstIdx === selectedCount - $chosenSelected.length);

            $modal.find('.ucm-count').text(format(text.displayedCount, selectedCount, total));
            $modal.find('.ucm-none-selected').toggleClass('d-none', selectedCount > 0);
            $save.prop('disabled', selectedCount === 0);
            renderPreview();
        }

        // ---- events -----------------------------------------------------------
        $modal.find('.ucm-list').on('click', '.ucm-item', function (e) {
            const $list = $(this).parent();
            let mode = 'single';
            if (e.shiftKey) mode = 'range';
            else if (e.ctrlKey || e.metaKey) mode = 'toggle';
            choose($list, $(this), mode);
            $list.trigger('focus');
        });

        $modal.find('.ucm-list').on('dblclick', '.ucm-item', function () {
            const $list = $(this).parent();
            choose($list, $(this), 'single');
            transfer($list);
        });

        $modal.find('.ucm-list').on('keydown', function (e) {
            const $list = $(this);
            const $items = visibleItems($list);
            if (!$items.length) return;
            const $active = activeItem($list);
            const idx = $items.index($active);

            if ((e.key === 'ArrowUp' || e.key === 'ArrowDown') && e.altKey) {
                if ($list.is($selected)) {
                    if (!chosen($selected).length) choose($list, $active, 'single');
                    reorder(e.key === 'ArrowUp' ? -1 : 1);
                }
            } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown' || e.key === 'Home' || e.key === 'End') {
                let next = idx;
                if (e.key === 'ArrowUp') next = Math.max(0, idx - 1);
                if (e.key === 'ArrowDown') next = Math.min($items.length - 1, idx + 1);
                if (e.key === 'Home') next = 0;
                if (e.key === 'End') next = $items.length - 1;
                choose($list, $items.eq(next), e.shiftKey ? 'range' : 'single');
            } else if (e.key === ' ') {
                choose($list, $active, 'toggle');
            } else if (e.key === 'Enter') {
                if (!chosen($list).length) choose($list, $active, 'single');
                transfer($list);
            } else if (e.key.toLowerCase() === 'a' && (e.ctrlKey || e.metaKey)) {
                setChosen($items, true);
                clearChosen(other($list));
                refresh();
            } else {
                return;
            }
            e.preventDefault();
        });

        $modal.find('.ucm-list').on('focus', function () {
            setActive($(this), activeItem($(this)));
        });

        $modal.find('.ucm-add').on('click', () => transfer($available));
        $modal.find('.ucm-remove').on('click', () => transfer($selected));
        $modal.find('.ucm-up').on('click', () => reorder(-1));
        $modal.find('.ucm-down').on('click', () => reorder(1));
        $search.on('input', () => { applySearch(); refresh(); });

        // Drag-and-drop between and within lists (same SortableJS setup as worksheet/scoresheet)
        const sortables = [];
        if (typeof Sortable === 'function') {
            const group = { name: id, pull: true, put: true };
            sortables.push(new Sortable($available[0], {
                group, animation: 150, sort: false, ghostClass: 'blue-background',
                onAdd: function (evt) { setChosen($(evt.item), false); sortAvailable(); applySearch(); refresh(); }
            }));
            sortables.push(new Sortable($selected[0], {
                group, animation: 150, sort: reorderable, ghostClass: 'blue-background',
                onChange: renderPreview,
                onAdd: function (evt) { setChosen($(evt.item), false); refresh(); },
                onEnd: refresh
            }));
        }

        $save.on('click', function () {
            const order = $selected.children('.ucm-item').map((i, el) => ({ original: Number($(el).attr('data-original')), visible: true })).get()
                .concat($available.children('.ucm-item').map((i, el) => ({ original: Number($(el).attr('data-original')), visible: false })).get());
            apply(dt, order, reorderable);
            modal.hide();
        });

        refresh();
        $modal.appendTo(document.body);

        const modal = new bootstrap.Modal($modal[0]);
        $modal.on('shown.bs.modal', () => $available.trigger('focus'));
        $modal.on('hidden.bs.modal', function () {
            sortables.forEach(s => s.destroy());
            modal.dispose();
            $modal.remove();
            $(triggerNode).trigger('focus');
        });
        modal.show();
    }

    /**
     * Applies the edited configuration to the table in one pass.
     * @param {Array<{original:number, visible:boolean}>} config - managed columns in their new order
     *        (selected columns first in display order, then hidden ones)
     */
    function apply(dt, config, reorderable) {
        // 1. Visibility (redraw deferred until the end)
        let visibilityChanged = false;
        config.forEach(function (c) {
            const column = dt.column(toCurrent(dt, c.original));
            if (column.visible() !== c.visible) {
                column.visible(c.visible, false);
                visibilityChanged = true;
            }
        });

        // 2. Order: managed columns are placed, in their new sequence, into the display
        //    slots they already occupy; unmanaged columns (e.g. select, actions) stay put.
        let orderChanged = false;
        if (reorderable) {
            // order() returns original indexes by display position; set them back with original=true
            const currentOrder = dt.colReorder.order();
            const slots = config.map(c => toCurrent(dt, c.original)).sort((a, b) => a - b);
            const newOrder = currentOrder.slice();
            slots.forEach((slot, k) => { newOrder[slot] = config[k].original; });
            orderChanged = newOrder.some((v, i) => v !== currentOrder[i]);
            if (orderChanged) {
                dt.colReorder.order(newOrder, true);
            }
        }

        if (visibilityChanged || orderChanged) {
            dt.columns.adjust().draw(false);
            dt.state.save();
        }
    }

    $.extend(DataTable.ext.buttons, {
        colManager: function (dt, conf) {
            return {
                text: function (dt) {
                    return conf.text || dt.i18n('buttons.colvis', 'Columns');
                },
                className: conf.className || 'buttons-colManager',
                attr: { 'aria-haspopup': 'dialog' },
                action: function (e, dt, node) {
                    open(dt, conf, node);
                }
            };
        }
    });
})(jQuery);
