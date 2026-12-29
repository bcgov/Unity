/**
 * Placeholder string displayed for null or undefined values in table cells.
 * @constant {string}
 */
const nullPlaceholder = '—';

/**
 * Filter button text descriptions indicating filter state.
 * @constant {Object}
 * @property {string} Default - Text when no filters are applied
 * @property {string} With_Filter - Text when filters are active
 */
const FilterDesc = {
    Default: 'Filter',
    With_Filter: 'Filter*',
};


// ============================================================================
// DataTables Button Extensions
// ============================================================================

/**
 * CSV export button that removes null placeholder values.
 * Extends the standard DataTables CSV button to replace placeholder characters
 * with empty strings in the exported file.
 *
 * @example
 * buttons: [
 *     {
 *         extend: 'csvNoPlaceholder',
 *         text: 'Export',
 *         title: 'MyData',
 *         nullPlaceholder: '—'  // Optional, defaults to global nullPlaceholder
 *     }
 * ]
 */
if ($.fn.dataTable !== undefined && $.fn.dataTable.ext) {
    $.fn.dataTable.ext.buttons.csvNoPlaceholder = {
        extend: 'csv',
        exportOptions: {
            columns: ':visible:not(.notexport)',
            orthogonal: 'fullName',
            format: {
                body: function (data, row, column, node) {
                    let placeholder = this.nullPlaceholder || nullPlaceholder;
                    return data === placeholder ? '' : data;
                },
            },
        },
        customize: function (csv, config) {
            // Additional customization can be added here if needed
            return csv;
        },
    };

    $.fn.dataTable.Buttons.defaults.dom.button.className = 'btn custom-table-btn flex-none';
    $.fn.dataTable.Buttons.defaults.dom.button.liner.tag = false;
}

// ============================================================================
// DataTables API Extensions
// ============================================================================

/**
 * Binds an external search input to the DataTable's search functionality.
 * Provides proper event namespacing and automatic cleanup on table destroy.
 *
 * @name externalSearch
 * @summary Link an external input element to DataTable's search
 *
 * @param {string|jQuery} selector - jQuery selector or element for the search input
 * @param {object} [options] - Configuration options
 * @param {number} [options.delay=300] - Debounce delay in milliseconds
 * @param {boolean} [options.syncOnInit=true] - Sync search value on initialization
 * @returns {DataTable.Api} DataTables API instance for chaining
 *
 * @example
 *   // Basic usage
 *   let table = $('#example').DataTable();
 *   table.externalSearch('#mySearchInput');
 *
 * @example
 *   // With options
 *   table.externalSearch('#mySearchInput', {
 *       delay: 500,
 *       syncOnInit: false
 *   });
 */
if ($.fn.dataTable !== undefined && $.fn.dataTable.Api) {
    $.fn.dataTable.Api.register(
        'externalSearch()',
        function (selector, options) {
            let opts = $.extend(
                {
                    delay: 300,
                    syncOnInit: true,
                },
                options
            );

            return this.iterator('table', function (settings) {
                let api = new $.fn.dataTable.Api(settings);
                let $input = $(selector);
                let namespace = '.dtExternalSearch';
                let timer;

                if (!$input.length) {
                    console.warn(
                        'DataTables externalSearch: Selector "' +
                            selector +
                            '" not found'
                    );
                    return;
                }

                // Sync initial value if enabled
                if (opts.syncOnInit) {
                    let inputVal = $input.val();
                    let currentSearch = api.search();

                    // If input already has a value (e.g. from browser form persistence),
                    // apply it to the DataTable search
                    if (inputVal && inputVal !== currentSearch) {
                        api.search(inputVal).draw();
                    }
                    // Otherwise, sync DataTable's search value to the input
                    else if (currentSearch && !inputVal) {
                        $input.val(currentSearch);
                    }
                }

                // Debounced search handler
                let doSearch = function () {
                    clearTimeout(timer);
                    timer = setTimeout(function () {
                        let val = $input.val();
                        if (api.search() !== val) {
                            api.search(val).draw();
                        }
                        // Update FilterRow button state if plugin is initialized
                        if (
                            settings._filterRow &&
                            typeof settings._filterRow._updateButtonState ===
                                'function'
                        ) {
                            settings._filterRow._updateButtonState();
                        }
                    }, opts.delay);
                };

                // Bind input event with namespace
                $input.on('input' + namespace + ' keyup' + namespace, doSearch);

                // Cleanup on table destroy
                api.one('destroy' + namespace, function () {
                    clearTimeout(timer);
                    $input.off(namespace);
                });
            });
        }
    );
}





/**
 * Initializes a DataTable with comprehensive configuration including filtering, column management,
 * state persistence, and custom button controls.
 *
 * @param {Object} options - Configuration options for the DataTable
 * @param {jQuery} options.dt - jQuery element to initialize as DataTable
 * @param {Array<string>} [options.defaultVisibleColumns=[]] - Column names visible by default
 * @param {Array<Object>} options.listColumns - Column definitions with name, data, title, render, etc.
 * @param {number|string|Object} options.defaultSortColumn - Index or name of column to sort by default
 * @param {string} options.dataEndpoint - API endpoint URL for fetching table data
 * @param {Function|Object} options.data - Data source or function returning request parameters
 * @param {Function} [options.responseCallback] - Custom callback to transform API response
 * @param {Array<Object>} options.actionButtons - DataTables button configurations
 * @param {boolean} options.serverSideEnabled - Enable server-side processing
 * @param {boolean} options.pagingEnabled - Enable pagination
 * @param {boolean} options.reorderEnabled - Enable column reordering
 * @param {Object} options.languageSetValues - DataTables language/localization settings
 * @param {string} options.dynamicButtonContainerId - DOM ID where buttons are rendered
 * @param {boolean} [options.useNullPlaceholder=false] - Replace nulls with placeholder character
 * @param {string} [options.externalSearchId='search'] - ID of external search input element
 * @param {string} [options.externalFilterButtonId='btn-toggle-filter'] - ID of external filter button element
 * @param {boolean} [options.disableColumnSelect=false] - Disable column visibility toggle
 * @param {string} [options.columnSelectButtonText='Columns'] - Text or HTML for the column visibility button
 * @param {'dropdown'|'manager'} [options.columnSelectMode='dropdown'] - 'dropdown' keeps the colvisAlpha toggle list; 'manager' opens the colManager dialog (show/hide + drag reorder + preview)
 * @param {Object} [options.columnManagerText] - Localized text overrides for the colManager dialog (see DEFAULT_TEXT in plugins/columnManager.js)
 * @param {Array<Object>} [options.listColumnDefs] - Additional columnDefs configurations
 * @param {Function} [options.onStateSaveParams] - Hook for additional state save parameters
 * @param {Function} [options.onStateLoadParams] - Hook for additional state load parameters
 * @param {Function} [options.onStateLoaded] - Hook called after state is loaded
 * @param {Object} [options.savedColumnNameAliases] - Previous column names mapped to current names
 * @param {boolean} [options.persistSearchState=true] - Persist global, external, and column search values
 * @param {boolean} [options.fixedHeaders=false] - Enable fixed header with dynamically sized scrollable body
 * @returns {DataTable} Initialized DataTable API instance
 *
 * @example
 * const table = initializeDataTable({
 *     dt: $('#myTable'),
 *     listColumns: columns,
 *     defaultVisibleColumns: ['id', 'name', 'status'],
 *     dataEndpoint: '/api/data',
 *     actionButtons: [{ extend: 'csvNoPlaceholder', text: 'Export' }],
 *     useNullPlaceholder: true
 * });
 */
function initializeDataTable(options) {
    const {
        dt,
        defaultVisibleColumns = [],
        listColumns,
        defaultSortColumn,
        dataEndpoint,
        data,
        responseCallback,
        actionButtons,
        serverSideEnabled,
        pagingEnabled,
        reorderEnabled,
        languageSetValues,
        dynamicButtonContainerId,
        useNullPlaceholder = false,
        externalSearchId = 'search',
        externalFilterButtonId='btn-toggle-filter',
        disableColumnSelect = false,
        columnSelectButtonText = 'Columns',
        columnSelectMode = 'dropdown',
        columnManagerText = {},
        listColumnDefs,
        onStateSaveParams, //External hooks for save/load/loaded
        onStateLoadParams,
        onStateLoaded,
        savedColumnNameAliases = {},
        persistSearchState = true,
        fixedHeaders = false,
        lengthMenu = [25, 50, 75, 100, -1],
        deferRender = false,
        enableContextMenu = false,
        contextMenuActionsSelector = '[data-selector$="-table-actions"]',
        contextMenuLabels = {},
        contextMenuRowUrl,
        disableFilterColumns = false
    } = options;

    // Process columns and visibility
    let tableColumns = assignColumnIndices(listColumns);
    let visibleColumns = getVisibleColumnIndexes(tableColumns, defaultVisibleColumns);
    let defaultSortOrder = getDefaultSortOrder(tableColumns, defaultSortColumn);

    // Prepare action buttons
    let updatedActionButtons = prepareActionButtons(actionButtons, useNullPlaceholder, disableColumnSelect, columnSelectButtonText, columnSelectMode, columnManagerText);

    // Add CSS to prevent initial column squishing
    addDataTableFixCSS();

    // Add loading class initially
    dt.closest('.dt-container, .dataTables_wrapper').addClass('dt-loading');

    // Create the DataTable Configuration object
    let configuration = {
        serverSide: serverSideEnabled,
        paging: pagingEnabled,
        order: defaultSortOrder,
        searching: true,
        scrollX: true,
        scrollCollapse: true,
        autoWidth: true,
        deferRender: deferRender,
        deferLoading: serverSideEnabled ? 0 : null,
        ajax: abp.libs.datatables.createAjax(
            dataEndpoint,
            data,
            responseCallback ?? ((result) => ({
                recordsTotal: result.totalCount,
                recordsFiltered: result.totalCount,
                data: result?.items ?? result,
            }))
        ),
        select: {
            style: 'multiple',
            selector: 'td:not(:nth-child(8))',
        },
        colReorder: reorderEnabled,
        orderCellsTop: true,
        language: {
            ...languageSetValues,
            lengthMenu: 'Show _MENU_ _ENTRIES_',
            lengthLabels: {
                '-1': 'All'
            }
        },
        lengthMenu: lengthMenu,
        layout: {
            topStart: { search: { placeholder: 'Search' } },
            topEnd: { buttons: updatedActionButtons },
            bottomStart: null,
            bottomEnd: null,
            bottom1: {
                className: 'dt-unity-footer d-md-flex col-md',
                features: [{
                    info: { text: '_START_-_END_ of _TOTAL_' },
                    paging: { buttons: 3, boundaryNumbers: true, firstLast: true },
                    pageLength: {},
                }]
            },
        },
        initComplete: function () {
            const api = this.api();
            const aoColumns = api.settings()[0].aoColumns;

            // Set data-name attributes for columns
            api.columns().every(function (i) {
                const name = aoColumns[i].name;
                $(api.column(i).header()).attr('data-name', name);
            });

            // Remove loading class
            $(api.table().container()).removeClass('dt-loading');

            // Force column adjustment
            adjustColumnsWithRetry(api);

            // === REMOVED: Automatic scroll body resizing to prevent height feedback loops ===
        },
        preDrawCallback: function() {
            const api = this.api();
            const settings = api.settings()[0];
            if (!settings._columnsAdjusted) {
                try {
                    $(api.table().container()).addClass('dt-loading');
                    api.columns.adjust();
                    settings._columnsAdjusted = true;
                } catch (e) { console.warn('Pre-draw column adjustment failed:', e); }
            }
            return true;
        },
        drawCallback: function() {
            const api = this.api();
            $(api.table().container()).removeClass('dt-loading');

            // === REMOVED: Scroll body height recalculation to prevent feedback loops ===
        },
        columns: tableColumns,
        columnDefs: buildColumnDefs(visibleColumns, useNullPlaceholder, listColumnDefs),
        processing: true,
        stateSave: true,
        stateDuration: 0,
        externalSearchInputId: `#${externalSearchId}`,
        onStateSaveParams,
        onStateLoadParams,
        onStateLoaded,
        stateSaveParams: function (settings, data) {
            let externalSearch = $(settings.oInit.externalSearchInputId);
            if (externalSearch.length) data.externalSearch = externalSearch.val();
            
            // Call custom stateSave hook if provided
            if (typeof settings.oInit.onStateSaveParams === 'function') {
                settings.oInit.onStateSaveParams(settings, data);
            }

            if (!persistSearchState) {
                clearDataTableSearchState(data);
            }
        },
        stateLoadParams: function (settings, data) {
            // Remap saved column state onto the live column list by name, rather than
            // applying it positionally, so that state (including named "Saved Views")
            // saved before columns were added/removed/reordered can still be loaded
            // correctly. Always remapped (not just on a length mismatch) since a
            // same-count reorder or rename would otherwise still be misapplied by
            // position. Columns with no matching saved name fall back to the table's
            // configured default visibility (defaultVisibleColumns).
            if (data?.columns) {
                const savedColumnsByName = new Map(
                    data.columns.map(function (col) { return [col.name, col]; })
                );
                Object.entries(savedColumnNameAliases).forEach(function ([previousName, currentName]) {
                    const saved = savedColumnsByName.get(previousName);
                    if (saved && !savedColumnsByName.has(currentName)) {
                        savedColumnsByName.set(currentName, { ...saved, name: currentName });
                    }
                });
                data.columns = settings.aoColumns.map(function (col) {
                    const saved = savedColumnsByName.get(col.name);
                    if (saved) return saved;
                    return {
                        name: col.name,
                        visible: col.bVisible,
                        search: { search: '', smart: true, regex: false, caseInsensitive: true, return: false }
                    };
                });
            }

            if (Array.isArray(data?.order)) {
                data.order = data.order.map(function (order) {
                    if (Array.isArray(order) && typeof order[0] === 'string' &&
                        Object.hasOwn(savedColumnNameAliases, order[0])) {
                        return [savedColumnNameAliases[order[0]], ...order.slice(1)];
                    }
                    return order;
                });
            }

            if (data?.externalSearch) {
                let externalSearch = $(settings.oInit.externalSearchInputId);
                if (externalSearch.length) externalSearch.val(data.externalSearch);
            }

            // Validate length value to prevent invalid state issues after updates to lengthMenu options
            const availableLengths = Array.isArray(settings?.aLengthMenu)
                ? settings.aLengthMenu
                : [];

            if (data && availableLengths.length > 0) {
                const currentLength = data.length;
                if (currentLength === undefined || !availableLengths.includes(currentLength)) {
                    data.length = availableLengths[0];
                }
            }

            // Call custom stateLoad hook if provided
            if (typeof settings.oInit.onStateLoadParams === 'function') {
                settings.oInit.onStateLoadParams(settings, data);
            }

            if (!persistSearchState) {
                clearDataTableSearchState(data);
                $(settings.oInit.externalSearchInputId).val('');
            }
        },
        stateLoaded: function (settings, data) {
            let dtApi = new $.fn.dataTable.Api(settings);
            if (settings._filterRow) {
                setTimeout(() => {
                    const $filterRow = $('tr.tr-toggle-filter');
                    if ($filterRow.length) {
                        $filterRow.find('input.custom-filter-input').val('');
                        dtApi.columns().every(function () { this.search(''); });
                        let $headers = $(dtApi.table().header()).find('th');
                        let $filterCells = $filterRow.find('td, th');
                        $headers.each(function (displayIdx) {
                            restoreColumnFilterState(this, displayIdx, settings, data, dtApi, $filterCells);
                        });
                        if (typeof settings._filterRow._updateButtonState === 'function') {
                            settings._filterRow._updateButtonState();
                        }
                        // Trigger a redraw so the stored filters are reflected. Without this the
                        // filter values are restored by default via index, but possibly in the wrong
                        // column indexes, which leads to incorrectly filtered data (AB#31364)
                        dtApi.draw();
                    }
                }, 100);
            }

            // Force column adjustment only (with enhanced validation)
            const tableNode = dtApi.table().node();
            if (tableNode && $(tableNode).length && $(tableNode).is(':visible')) {
                const $wrapper = $(tableNode).closest('.dt-container, .dataTables_wrapper');
                const $scrollBody = $wrapper.find('.dt-scroll-body');
                
                // Only adjust columns if scroll body exists and has dimensions
                if ($scrollBody.length && $scrollBody[0].offsetHeight > 0) {
                    try { 
                        dtApi.columns.adjust(); 
                    }
                    catch (err) { 
                        console.warn('Column adjustment failed in stateLoaded:', err); 
                    }
                }
            }

            // Call custom loaded hook if provided
            if (typeof settings.oInit.onStateLoaded === 'function') {
                settings.oInit.onStateLoaded(dtApi, data);
            }
        },
    };

    if (fixedHeaders) {
        configuration.scrollY = 'calc(100vh - 325px)'; // Initial value – ScrollResize plugin will recalculate dynamically
    }

    let iDt = new DataTable(dt, configuration);

    // Initialize FilterRow plugin
    initializeFilterRowPlugin(iDt, externalFilterButtonId, disableFilterColumns);

    // Move buttons to designated container
    moveButtonsToContainer(iDt, updatedActionButtons, dynamicButtonContainerId);

    // Initialize table
    init(iDt);

    // Setup external search input
    setupExternalSearch(iDt, externalSearchId);

    // Prevent row selection when clicking on links inside cells
    iDt.on('user-select', function (e, dt, type, cell, originalEvent) {
        if (originalEvent.target.nodeName.toLowerCase() === 'a') e.preventDefault();
    });

    // Initialize ScrollResize plugin for dynamic scroll body sizing
    if (fixedHeaders && DataTable.ScrollResize) {
        iDt.settings()[0]._scrollResize = new DataTable.ScrollResize(iDt);
    }

    // Initialize Context Menu plugin if enabled
    if (enableContextMenu && typeof globalThis.initializeTableContextMenu === 'function') {
        initializeTableContextMenu(iDt, {
            enabled: true,
            actionsSelector: contextMenuActionsSelector,
            copyEnabled: true,
            labels: contextMenuLabels,
            rowUrl: contextMenuRowUrl
        });
    }

    return iDt;
}

/**
 * Removes search values while leaving the rest of the saved DataTable state intact.
 * This is applied during both state load and save so previously persisted searches
 * are ignored and are replaced with clean state on the next draw.
 * @param {Object} data - DataTables state object
 */
function clearDataTableSearchState(data) {
    if (!data) {
        return;
    }

    if (data.search) {
        data.search.search = '';
    }

    data.externalSearch = '';

    if (Array.isArray(data.columns)) {
        data.columns.forEach(function (column) {
            if (column.search) {
                column.search.search = '';
            }
        });
    }
}


// ============================================================================
// DataTables Button Extensions
// ============================================================================
if ($.fn.dataTable !== undefined && $.fn.dataTable.ext) {
    $.fn.dataTable.ext.buttons.csvNoPlaceholder = {
        extend: 'csv',
        exportOptions: {
            columns: ':visible:not(.notexport)',
            orthogonal: 'fullName',
            format: {
                body: function (data) {
                    let placeholder = this.nullPlaceholder || nullPlaceholder;
                    return data === placeholder ? '' : data;
                },
            },
        },
        customize: function (csv) {
            return csv;
        },
    };
}

// ============================================================================
// DataTables API Extensions
// ============================================================================
if ($.fn.dataTable !== undefined && $.fn.dataTable.Api) {
    $.fn.dataTable.Api.register('externalSearch()', function (selector, options) {
        let opts = $.extend({ delay: 300, syncOnInit: true }, options);
        return this.iterator('table', function (settings) {
            let api = new $.fn.dataTable.Api(settings);
            let $input = $(selector);
            let namespace = '.dtExternalSearch';
            let timer;

            if (!$input.length) return;

            if (opts.syncOnInit) {
                let inputVal = $input.val();
                let currentSearch = api.search();
                if (inputVal && inputVal !== currentSearch) api.search(inputVal).draw();
                else if (currentSearch && !inputVal) $input.val(currentSearch);
            }

            let doSearch = function () {
                clearTimeout(timer);
                timer = setTimeout(function () {
                    let val = $input.val();
                    if (api.search() !== val) api.search(val).draw();
                    if (settings._filterRow && typeof settings._filterRow._updateButtonState === 'function') {
                        settings._filterRow._updateButtonState();
                    }
                }, opts.delay);
            };

            $input.on('input' + namespace + ' keyup' + namespace, doSearch);

            api.one('destroy' + namespace, function () {
                clearTimeout(timer);
                $input.off(namespace);
            });
        });
    });
}

// ============================================================================
// Column Filter / Button / Helper Functions
// ============================================================================

/**
 * Restores the filter state for a single column in the DataTable.
 * Extracts saved search values from state data and applies them to filter inputs and column searches.
 *
 * @param {HTMLElement} columnHeader - The header element being processed
 * @param {number} displayIdx - Display index of the column
 * @param {Object} settings - DataTables settings object
 * @param {Object} data - Saved state data
 * @param {DataTable.Api} dtApi - DataTables API instance
 * @param {jQuery} $filterCells - jQuery collection of filter row cells
 */
function restoreColumnFilterState(columnHeader, displayIdx, settings, data, dtApi, $filterCells) {
    let colName = $(columnHeader).attr('data-name');
    if (!colName) return;

    let originalIdx = settings.aoColumns.findIndex((col) => col.name === colName);
    if (originalIdx === -1 || !data.columns[originalIdx]) return;

    let savedCol = data.columns[originalIdx];
    let searchValue = savedCol?.search?.search || '';

    // When filtering, cells only exist for visible columns. The displayIdx could map
    // incorrectly when the column is then hidden or reordered. Look up directly by
    // the data-column-name rather than the index provided.
    let $input = $filterCells
        .find('input.custom-filter-input')
        .filter(function () {
            return $(this).attr('data-column-name') === colName;
        });

    if ($input.length && searchValue) {
        $input.val(searchValue);

        // Resolve the column by name rather than index to avoid reordering issues.
        let col = dtApi.column(`${colName}:name`);
        if (col.length) {
            col.search(searchValue);
        }
    }
}

/**
 * Prepares action buttons for DataTable, handling CSV export and column visibility.
 * @param {Array<Object>} actionButtons - Original button configurations
 * @param {boolean} useNullPlaceholder - Whether to use csvNoPlaceholder extension
 * @param {boolean} disableColumnSelect - Whether to disable column visibility toggle
 * @param {string} [columnSelectButtonText='Columns'] - Text or HTML for the column visibility button
 * @param {string} [columnSelectMode='dropdown'] - 'dropdown' (colvisAlpha) or 'manager' (colManager dialog)
 * @param {Object} [columnManagerText] - Localized text overrides for the colManager dialog
 * @returns {Array<Object>} Processed button configurations
 */
function prepareActionButtons(actionButtons, useNullPlaceholder, disableColumnSelect, columnSelectButtonText = 'Columns', columnSelectMode = 'dropdown', columnManagerText = {}) {
    let updatedActionButtons = actionButtons.map((button) => {
        if (useNullPlaceholder && button.extend === 'csv') {
            return { ...button, extend: 'csvNoPlaceholder' };
        }
        return button;
    });

    if (!disableColumnSelect) {
        updatedActionButtons.push({
            extend: columnSelectMode === 'manager' ? 'colManager' : 'colvisAlpha',
            text: columnSelectButtonText,
            className: 'custom-table-btn flex-none btn btn-secondary',
            columns: ':not(.notexport):not([data-name="select"])',
            columnText: function (dt, idx, title) { return title; },
            i18n: columnManagerText,
        });
    }

    return updatedActionButtons;
}

/**
 * Configures column definitions for DataTable.
 * @param {Array<number>} visibleColumns - Indices of visible columns
 * @param {boolean} useNullPlaceholder - Whether to use null placeholder
 * @param {Array<Object>} listColumnDefs - Additional column definitions
 * @returns {Array<Object>} Column definitions array
 */
function buildColumnDefs(visibleColumns, useNullPlaceholder, listColumnDefs) {
    const baseDefs = [
        { targets: visibleColumns, visible: true },
        { targets: '_all', visible: false, ...(useNullPlaceholder ? { defaultContent: nullPlaceholder } : {}) },
    ];
    if (Array.isArray(listColumnDefs) && listColumnDefs.length > 0) return [...baseDefs, ...listColumnDefs];
    return baseDefs;
}

/**
 * Sets up external search input binding if configured.
 * @param {DataTable} iDt - DataTable instance
 * @param {string} externalSearchId - ID of external search input
 */
function setupExternalSearch(iDt, externalSearchId) {
    if (!externalSearchId || !$('#' + externalSearchId).length) {
        return;
    }

    if (typeof iDt.externalSearch === 'function') {
        iDt.externalSearch('#' + externalSearchId, { delay: 300 });
    } else {
        console.warn(
            'DataTables externalSearch API not registered. Ensure table-utils.js API extensions are loaded.'
        );
    }
}

/**
 * Handles column adjustment with multiple retry attempts.
 * @param {DataTable.Api} api - DataTable API instance
 */
function adjustColumnsWithRetry(api) {
    const adjustColumns = () => {
        try {
            api.columns.adjust();
            setTimeout(() => api.draw('page'), 50);
        } catch (e) { console.warn('Initial column adjustment failed:', e); }
    };
    setTimeout(adjustColumns, 0);
    setTimeout(adjustColumns, 100);
}

/**
 * Initializes FilterRow plugin if available and button exists.
 * @param {DataTable} iDt - DataTable instance
 * @param {string} externalFilterButtonId - ID of external filter button element, skips initialization if null
 */
function initializeFilterRowPlugin(iDt, externalFilterButtonId, disableFilterColumns) {
    if (!externalFilterButtonId || !$('#' + externalFilterButtonId).length) return;
    if ($.fn.dataTable?.FilterRow && !disableFilterColumns) {
        const filterRow = new $.fn.dataTable.FilterRow(iDt.settings()[0], {
            buttonId: externalFilterButtonId,
            buttonText: FilterDesc.Default,
            buttonTextActive: FilterDesc.With_Filter,
            enablePopover: $.fn.popover !== undefined,
        });
        iDt.settings()[0]._filterRow = filterRow;
    } else console.warn('FilterRow plugin not loaded. Include plugins/filterRow.js before table-utils.js');
}

/**
 * Moves DataTable buttons to designated container.
 * @param {DataTable} iDt - DataTable instance
 * @param {Array<Object>} updatedActionButtons - Button configurations
 * @param {string} dynamicButtonContainerId - Target container ID
 */
function moveButtonsToContainer(iDt, updatedActionButtons, dynamicButtonContainerId) {
    if (!updatedActionButtons || updatedActionButtons.length === 0) return;
    const buttonsContainer = iDt.buttons().container();
    if (buttonsContainer.length && $(`#${dynamicButtonContainerId}`).length) {
        buttonsContainer.prependTo(`#${dynamicButtonContainerId}`);
    }
}


// ============================================================================
// Other previously existing functions (init, getSelectColumn, assignColumnIndices, etc.) remain unchanged
// ============================================================================
/**
 * Creates a number formatter for Canadian currency (CAD).
 * @returns {Intl.NumberFormat} Configured number formatter instance
 */
function createNumberFormatter() {
    return new Intl.NumberFormat('en-CA', {
        style: 'currency',
        currency: 'CAD',
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    });
}

/**
 * Adds CSS to prevent column squishing during DataTable initialization.
 */
function addDataTableFixCSS() {
    if (!$('#dt-column-fix-css').length) {
        $('<style id="dt-column-fix-css"> table.dataTable { width: 100%; } .dt-loading { visibility: hidden; } .dt-scroll-body { min-height: 20px; } </style>').appendTo('head');
    }
}

/**
 * Assigns sequential index values to columns that don't have one.
 * Preserves existing indices and continues numbering from the highest existing index.
 * @param {Array<Object>} columnsArray - Array of column definition objects
 * @returns {Array<Object>} Column array with all indices assigned
 */
function assignColumnIndices(columnsArray) {
    if (!Array.isArray(columnsArray) || columnsArray.length === 0) {
        return [];
    }

    const maxExistingIndex = Math.max(
        ...columnsArray
            .filter(
                (col) =>
                    'index' in col &&
                    col.index !== undefined &&
                    col.index !== ''
            )
            .map((col) => Number.parseInt(col.index))
            .concat(-1)
    );

    let nextIndex = maxExistingIndex + 1;
    return columnsArray.map((column) => {
        // Preserve existing index if it exists
        if (column.index !== undefined && column.index !== '') {
            return column;
        }

        // Assign new index starting after max existing index
        return {
            ...column,
            index: nextIndex++,
        };
    });
}

/**
 * Determines which column indices should be visible based on column names.
 * Always includes index 0 (typically the select column).
 * @param {Array<Object>} columns - Array of column definitions with name/data/index properties
 * @param {Array<string>} visibleColumnsArray - Names of columns that should be visible
 * @returns {Array<number>} Sorted array of column indices to show
 */
function getVisibleColumnIndexes(columns, visibleColumnsArray) {
    let indexes = [];

    if (Array.isArray(visibleColumnsArray) && visibleColumnsArray.length > 0) {
        // Get indexes from provided visible column names.
        indexes = visibleColumnsArray
            .map(
                (colName) =>
                    columns.find(
                        (col) => col.name === colName || col.data === colName
                    )?.index
            )
            .filter((index) => index !== undefined);
    } else {
        // If visibleColumnsArray is empty, include all column indexes.
        indexes = columns
            .map((col) => col.index)
            .filter((index) => index !== undefined);
    }

    // Always add 0 if not already present
    if (!indexes.includes(0)) {
        indexes.push(0);
    }

    return indexes.sort((a, b) => a - b);
}

/**
 * Creates a column definition for a checkbox selection column.
 * Typically used as the first column (index 0) for row selection.
 * @param {string} title - Tooltip text for individual row checkboxes
 * @param {string} dataField - Data property to bind for checkbox IDs
 * @param {string} uniqueTableId - Unique identifier for the table instance
 * @returns {Object} DataTables column definition object
 */
function getSelectColumn(title, dataField, uniqueTableId) {
    return {
        title: `<input class="checkbox-select select-all-${uniqueTableId}"  type="checkbox">`,
        orderable: false,
        className: 'notexport text-center',
        data: dataField,
        name: 'select',
        index: 0,
        render: function (data) {
            return `<input class="checkbox-select chkbox" id="row_${data}" type="checkbox" value="" title="${title}">`;
        },
    };
}

/**
 * Initializes the DataTable by clearing default button classes.
 * Note: Search state is preserved and restored by stateSave/stateLoad and FilterRow plugin.
 * @param {DataTable} iDt - DataTable API instance
 */
function init(iDt) {
    $('.custom-table-btn').removeClass('dt-button buttons-csv buttons-html5');
}

// initializeFilterButtonPopover function removed - replaced by FilterRow plugin

/**
 * Toggles the visibility of the filter row in the DataTable.
 * @deprecated This function appears unused in the current codebase
 */
function toggleFilterRow() {
    $(this).popover('toggle');
    $('#dtFilterRow').toggleClass('hidden');
}

/**
 * Finds a DataTable column by its header title text.
 * @param {string} title - Text content of the column header
 * @param {DataTable} dataTable - DataTable API instance
 * @returns {Object} DataTable column API object
 */
function findColumnByTitle(title, dataTable) {
    let columnIndex = dataTable
        .columns()
        .header()
        .map((c) => $(c).text())
        .indexOf(title);

    let res = dataTable.column(columnIndex);
    return res;
}

/**
 * Retrieves a column definition object by its name property.
 * @param {string} name - Name of the column to find
 * @param {Array<Object>} columns - Array of column definition objects
 * @returns {Object|undefined} Column definition or undefined if not found
 */
function getColumnByName(name, columns) {
    return columns.find((obj) => obj.name === name);
}

/**
 * Event handler for the select-all checkbox in DataTables.
 * Publishes PubSub events to notify subscribers of select/deselect all actions.
 */
$('.data-table-select-all').click(function () {
    if ($('.data-table-select-all').is(':checked')) {
        PubSub.publish('datatable_select_all', true);
    } else {
        PubSub.publish('datatable_select_all', false);
    }
});

/**
 * Returns common action button configurations for DataTables including Filter and Export.
 * Export button is hidden by default and can be toggled with Ctrl+Alt+Shift+E.
 * Uses the csvNoPlaceholder button extension for proper null handling.
 *
 * @param {string} exportTitle - Title text for the exported CSV file
 * @returns {Array<Object>} Array of DataTables button configuration objects
 *
 * @example
 * const buttons = commonTableActionButtons('MyReport');
 * // Returns filter button and csvNoPlaceholder export button
 */
function commonTableActionButtons(exportTitle) {
    return [
        {
            text: 'Filter',
            id: 'btn-toggle-filter',
            className: 'btn-secondary custom-table-btn m-0',
            action: function (e, dt, node, config) {},
            attr: {
                id: 'btn-toggle-filter',
            },
        },
        {
            extend: 'csvNoPlaceholder',
            text: 'Export',
            title: exportTitle,
            className:
                'custom-table-btn flex-none btn btn-secondary hidden-export-btn d-none',
        },
    ];
}

/**
 * Global keyboard shortcut handler to toggle visibility of hidden export buttons.
 * Listens for Ctrl+Alt+Shift+E and toggles the d-none class on .hidden-export-btn elements.
 * @listens document#keydown
 */
$(document).keydown(function (e) {
    if (e.ctrlKey && e.altKey && e.shiftKey && e.key === 'E') {
        // Toggle d-none class on elements with hidden-export class
        $('.hidden-export-btn').toggleClass('d-none');

        // Prevent default behavior
        e.preventDefault();
        return false;
    }
});

/**
 * Adds a Cancel button to every DataTables StateRestore ("Save View") pop-up:
 * Create View, Rename View, Delete View and Delete All Views.
 * The library only offers the small "x" in the corner, so Cancel closes the
 * modal the same way: by clicking the background overlay, which the library
 * listens to (Escape does the same).
 * @listens document#dtsr-modal-inserted
 */
$(document).on('dtsr-modal-inserted', function () {
    const cancelText =
        globalThis.abp?.localization?.localize?.('Cancel', 'AbpUi') ?? 'Cancel';

    $('div.dtsr-confirmation div.dtsr-confirmation-buttons, div.dtsr-creation div.dtsr-modal-foot').each(function () {
        const buttonRow = $(this);
        if (buttonRow.children('.dtsr-cancel-button').length > 0) {
            return;
        }

        $('<button type="button" class="dtsr-cancel-button btn btn-secondary ms-2"></button>')
            .text(cancelText)
            .on('click', function () {
                $('div.dtsr-background').trigger('click');
            })
            .appendTo(buttonRow);
    });
});

/**
 * Resolves a column index by its name or data field.
 * @param {Array<Object>} columns - Column definitions
 * @param {string} name - Column name or data field
 * @returns {number|null} Column index or null if not found
 */
function resolveColumnIndexByName(columns, name) {
    if (!name) return null;
    const match = columns.find((col) => col.name === name || col.data === name);
    return match?.index ?? null;
}

/**
 * Builds a DataTables-compliant default sort order array from various input shapes.
 * Supports numeric index, column name, or object with index/name and dir.
 * @param {Array<Object>} columns - Column definitions (with assigned indices)
 * @param {number|string|Object} defaultSortColumn - Sort descriptor
 * @returns {Array<Array>|Object} DataTables OrderIdx array or OrderName object
 */
function getDefaultSortOrder(columns, defaultSortColumn) {
    // Numeric index
    if (typeof defaultSortColumn === 'number' && !Number.isNaN(defaultSortColumn)) {
        return [[defaultSortColumn, 'asc']];
    }

    // Column name
    if (typeof defaultSortColumn === 'string' && defaultSortColumn.trim() !== '') {
        const resolved = resolveColumnIndexByName(columns, defaultSortColumn);
        if (resolved !== null) {
            return [[defaultSortColumn, 'asc']];
        }
    }

    // Object with index/name + dir or array
    if (
        defaultSortColumn &&
        typeof defaultSortColumn === 'object'
    ) {
        return defaultSortColumn;
    }

    return [];
}

