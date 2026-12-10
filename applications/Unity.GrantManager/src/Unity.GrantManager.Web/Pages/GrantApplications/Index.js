$(function () {
    // Check if createNumberFormatter exists
    if (typeof createNumberFormatter !== 'function') {
        console.error('createNumberFormatter is not defined. Ensure table-utils.js is loaded before Index.js');
        return;
    }

    const formatter = createNumberFormatter();
    const l = abp.localization.getResource('GrantManager');
    const defaultQuickDateRange = 'last6months';
    const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const canViewApplicants = abp.auth.isGranted('Unity.GrantManager.ApplicantManagement.Applicant');
    const dtTextRenderer = $.fn.dataTable.render.text();

    let dt = $('#GrantApplicationsTable');
    let dataTable;

    //For stateRestore label in modal
    let languageSetValues = {
        buttons: {
            stateRestore: 'View %d'
        },
        stateRestore:
        {
            creationModal: {
                title: 'Create View',
                name: 'Name',
                button: 'Save',
            },
            emptyStates: 'No saved views',
            renameTitle: 'Rename View',
            renameLabel: 'New name for "%s"',
            removeTitle: 'Delete View',
            removeConfirm: 'Are you sure you want to delete "%s"?',
            removeSubmit: 'Delete',
            duplicateError: 'A view with this name already exists.',
            removeError: 'Failed to remove view.',
        }
    }

    let actionButtons = [
        {
            extend: 'csv',
            text: '<i class="fa-solid fa-file-arrow-down" aria-hidden="true"></i> Export',
            className: 'custom-table-btn flex-none btn btn-secondary',
            exportOptions: {
                columns: ':visible:not(.notexport)',
                orthogonal: 'fullName',
            }
        },
        {
            extend: 'savedStates',
            className: 'custom-table-btn flex-none btn btn-secondary grp-savedStates',
            config: {
                creationModal: true,
                splitSecondaries: [
                    { extend: 'updateState', text: '<i class="fa-regular fa-floppy-disk" ></i> Update'},
                    { extend: 'renameState', text: '<i class="fa-regular fa-pen-to-square" ></i> Rename'},
                    { extend: 'removeState', text: '<i class="fa-regular fa-trash-can" ></i> Delete'}
                ]
            },
            buttons: [
                { extend: 'createState', text: 'Save As View' },
                {
                    text: "Reset to Default View",
                    action: function (e, dt, node, config)
                    {
                        let dtInit = dt.init();
                        let initialSortOrder = dtInit?.order ?? [];

                        dt.columns().visible(false);

                        // List of all columns not including default columns
                        const allColumnNames = dt.settings()[0].aoColumns.map(col => col.name).filter(colName => !defaultVisibleColumns.includes(colName));
                        const orderedIndexes = [];

                        // Set the visible columns, and collect id's for the reorder
                        defaultVisibleColumns.forEach((colName) => {
                            const colIdx = dt.column(`${colName}:name`).index();
                            if (colIdx !== undefined && colIdx !== -1) {
                                dt.column(colIdx).visible(true);
                                orderedIndexes.push(colIdx);
                            }
                        });

                        // Column reorder only works if all columns included in new order, so get the rest of the columns
                        allColumnNames.forEach((colName) => {
                            const colIdx = dt.column(`${colName}:name`).index();
                            if (colIdx !== undefined && colIdx !== -1) {
                                orderedIndexes.push(colIdx);
                            }
                        })
                        dt.colReorder.order(orderedIndexes);
                        dt.columns.adjust();

                        if (typeof dt.filterRow === 'function') {
                            const filterRowApi = dt.filterRow();
                            if (filterRowApi && typeof filterRowApi?.clearFilters === 'function') {
                                filterRowApi.clearFilters();
                            }
                        }
                        else {
                            $('#search, .custom-filter-input').val('');
                            dt.columns().search('');
                            dt.search('');
                            dt.order(initialSortOrder);
                        }

                        // Reset date range filters
                        const range = getDateRange(defaultQuickDateRange);
                        setDateRangeFilters(defaultQuickDateRange, range);
                        setDateRangeLocalStorage(defaultQuickDateRange, range);
                        toggleCustomDateInputs(defaultQuickDateRange === 'custom');

                        // Reload table data with updated filters
                        dt.ajax.reload(null, false);

                        // Close the dropdown
                        dt.buttons('.grp-savedStates')
                            .container()
                            .find('.dt-button-collection')
                            .hide();
                        $('div.dt-button-background').trigger('click');
                    }
                },
                { extend: 'removeAllStates', text: 'Delete All Views' },
                {
                    extend: 'spacer',
                    style: 'bar',
                }
            ]
        }
    ];

    const listColumns = getColumns();
    const defaultVisibleColumns = ['select',
        'applicantName',
        'category',
        'referenceNo',
        'submissionDate',
        'status',
        'subStatusDisplayValue',
        'community',
        'requestedAmount',
        'approvedAmount',
        'projectName',
        'applicantId',
        'applicationTag',
        'assignees'
    ]

    let grantTableFilters = {
        submittedFromDate: null,
        submittedToDate: null
    };
    let lastDateValidationError = null;

    const UIElements = {
        searchField: $('#search'),
        quickDateRange: $('#quickDateRange'),
        inputFilter: $('.date-input-filter'),
        submittedToInput: $('#submittedToDate'),
        submittedFromInput: $('#submittedFromDate'),
    };

    let responseCallback = function (result) {
        return {
            recordsTotal: result.totalCount,
            recordsFiltered: result.totalCount,
            data: formatItems(result.items)
        };
    };

    let formatItems = function (items) {
        // Previously used         
        //     const newData = items.map((item, index) => { return { ...item, rowCount: index }; });
        //     return newData;
        // While in clientside mode, we're always retrieving the full dataset. 
        // Can be reverted for server-side
        items.forEach((item, index) => {
            item.rowCount = index;
        });
        return items;
    }

    init();

    function init() {
        bindUIEvents();
        initializeSubmittedFilterDates();
        initializeDataTableAndEvents();
    }

    function initializeSubmittedFilterDates() {
        const today = formatDate(new Date());
        UIElements.submittedToInput.attr({ 'max': today });
        UIElements.submittedFromInput.attr({ 'max': today });

        let savedQuickRange = localStorage.getItem('GrantApplications_QuickRange') || defaultQuickDateRange;
        let savedFromDate = localStorage.getItem('GrantApplications_FromDate');
        let savedToDate = localStorage.getItem('GrantApplications_ToDate');

        let isCustomRange = savedQuickRange === 'custom';

        let range = isCustomRange
            ? {
                fromDate: savedFromDate || '',
                toDate: savedToDate || ''
            }
            : getDateRange(savedQuickRange);

        // Validate saved values before native date inputs can discard malformed dates.
        if ((isCustomRange && !validateDateRange(range.fromDate, range.toDate)) ||
            (!isCustomRange && !range)) {
            savedQuickRange = defaultQuickDateRange;
            range = getDateRange(savedQuickRange);
        }

        setDateRangeFilters(savedQuickRange, range);
        setDateRangeLocalStorage(savedQuickRange, range);
        toggleCustomDateInputs(savedQuickRange === 'custom');
    }

    function bindUIEvents() {
        UIElements.inputFilter.on('input change', handleInputFilterChange);
        UIElements.quickDateRange.on('change', handleQuickDateRangeChange);
    }

    function getDateValidationError(dateValue, element) {
        if (!dateValue) return null;

        const selectedDate = new Date(dateValue);
        if (Number.isNaN(selectedDate.getTime()) || selectedDate.toISOString().slice(0, 10) !== dateValue) {
            return 'ApplicationList:InvalidDateValue';
        }

        // Use the same date-only format for today and the input values.
        const today = new Date(formatDate(new Date()));
        const minDate = element.attr('min') ? new Date(element.attr('min')) : null;
        const maxDate = element.attr('max') ? new Date(element.attr('max')) : null;

        if (selectedDate > today) {
            return 'ApplicationList:DateInFuture';
        }
        if (minDate && selectedDate < minDate) {
            return 'ApplicationList:DateBeforeMinimum';
        }
        if (maxDate && selectedDate > maxDate) {
            return 'ApplicationList:DateAfterMaximum';
        }
        return null;
    }

    function validateDateRange(
        fromDate = UIElements.submittedFromInput.val(),
        toDate = UIElements.submittedToInput.val()
    ) {
        const fromError = getDateValidationError(fromDate, UIElements.submittedFromInput);
        const toError = getDateValidationError(toDate, UIElements.submittedToInput);
        let error = fromError || toError;

        UIElements.submittedFromInput.toggleClass('input-validation-error', !!fromError);
        UIElements.submittedToInput.toggleClass('input-validation-error', !!toError);

        if (!error && fromDate && toDate && new Date(fromDate) > new Date(toDate)) {
            error = 'ApplicationList:InvalidDateRange';
            UIElements.inputFilter.addClass('input-validation-error');
        }

        // A single date edit can fire both input and change events.
        const errorSignature = error ? `${error}:${fromDate}:${toDate}` : null;
        if (errorSignature && errorSignature !== lastDateValidationError) {
            abp.notify.error(l(error), l('ApplicationList:InvalidDate'));
        }
        lastDateValidationError = errorSignature;
        return !error;
    }

    function setDateRangeFilters(quickDateRange, range) {
        UIElements.quickDateRange.val(quickDateRange);

        if (range) { 
            const fromDate = range.fromDate ?? '';
            const toDate = range.toDate ?? '';
            UIElements.submittedFromInput.val(fromDate);
            UIElements.submittedToInput.val(toDate);
            UIElements.inputFilter.removeClass('input-validation-error');
            lastDateValidationError = null;
            grantTableFilters.submittedFromDate = fromDate;
            grantTableFilters.submittedToDate = toDate;
        }
    }

    function setDateRangeLocalStorage(quickDateRange, fromToRange) {
        localStorage.setItem('GrantApplications_QuickRange', quickDateRange || defaultQuickDateRange);
        if (fromToRange) {
            const fromDate = fromToRange.fromDate;
            const toDate = fromToRange.toDate;
            if (fromDate) {
                localStorage.setItem('GrantApplications_FromDate', fromDate);
            }
            else {
                localStorage.removeItem('GrantApplications_FromDate');
            }
            if (toDate) {
                localStorage.setItem('GrantApplications_ToDate', toDate);
            }
            else {
                localStorage.removeItem('GrantApplications_ToDate');
            }
        }
    }

    // Returns a formatted { fromDate, toDate } for the filter fields. 
    // Null if 'custom' or no input provided (assumes custom is default break)
    function getDateRange(rangeType) {
        let today = new Date();
        const toDate = formatDate(new Date());
        let fromDate;

        switch (rangeType) {
            case 'today':
                fromDate = toDate;
                break;
            case 'last7days':
                fromDate = formatDate(new Date(today.setDate(today.getDate() - 7)));
                break;
            case 'last30days':
                fromDate = formatDate(new Date(today.setDate(today.getDate() - 30)));
                break;
            case 'last3months':
                fromDate = formatDate(new Date(today.setMonth(today.getMonth() - 3)));
                break;
            case 'last6months':
                fromDate = formatDate(new Date(today.setMonth(today.getMonth() - 6)));
                break;
            case 'alltime':
                return { fromDate: null, toDate: null };
            case 'custom':
            default: 
                return null; // Don't modify dates for custom
        }

        return { fromDate, toDate };
    }
    function formatDate(date) {
        const year = date.getFullYear();
        const month = String(date.getMonth() + 1).padStart(2, '0');
        const day = String(date.getDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    function toggleCustomDateInputs(show) {
        if (show) {
            $('#customDateInputs').show();
        } else {
            $('#customDateInputs').hide();
        }
    }


    // =====================
    // Input filter change handler
    // =====================
    function handleInputFilterChange(event) {
        // An unfinished native date has an empty value; do not apply it as a cleared filter.
        if (UIElements.submittedFromInput[0].validity.badInput ||
            UIElements.submittedToInput[0].validity.badInput) {
            lastDateValidationError = null;
            return;
        }

        // Validate each edit, then apply valid filters when the date is committed.
        if (!validateDateRange() || event.type === 'input') return;

        grantTableFilters.submittedFromDate = UIElements.submittedFromInput.val();
        grantTableFilters.submittedToDate = UIElements.submittedToInput.val();

        //If the values for FromDate and ToDate are being set outside of the
        //quick drop down handler, custom SHOULD be shown, but set just in case
        UIElements.quickDateRange.val('custom');
        localStorage.setItem('GrantApplications_QuickRange', 'custom');

        localStorage.setItem("GrantApplications_FromDate", grantTableFilters.submittedFromDate);
        localStorage.setItem("GrantApplications_ToDate", grantTableFilters.submittedToDate);

        dataTable.ajax.reload(null, true);
    }
    function handleQuickDateRangeChange() {
        const selectedRange = $(this).val();

        if (selectedRange === 'custom') {
            // Show the custom date inputs and don't modify their values
            toggleCustomDateInputs(true);
            return;
        }

        // Hide custom date inputs for preset ranges
        toggleCustomDateInputs(false);

        // Get the date range for the selected option
        const range = getDateRange(selectedRange);
        setDateRangeFilters(selectedRange, range);
        setDateRangeLocalStorage(selectedRange, range);

        // Reload the table with new filters
        dataTable.ajax.reload(null, true);
    }

    function initializeDataTableAndEvents() {
        let initialLoad = true;
        let isRestoringState = false;
        let refreshDataTimeout = null;
        dataTable = initializeDataTable({
            dt,
            defaultVisibleColumns,
            listColumns,
            savedColumnNameAliases: {
                contact2FullName: 'contact2Name',
                signingAuthorityFullName: 'contact2Name',
                signingAuthorityTitle: 'contact2Title',
                signingAuthorityEmail: 'contact2Email',
                signingAuthorityBusinessPhone: 'contact2BusinessPhone',
                signingAuthorityCellPhone: 'contact2CellPhone'
            },
            columnSelectButtonText: '<i class="fa-solid fa-list-check" aria-hidden="true"></i> Columns',
            maxRowsPerPage: 10,
            defaultSortColumn: {
                name: 'submissionDate',
                dir: 'desc'
            },
            dataEndpoint: unity.grantManager.grantApplications.grantApplication.getList,
            data: function () {
                let requestedFields;
                if (dataTable) {
                    try {
                        const cols = dataTable.settings()[0].aoColumns;
                        requestedFields = cols
                            .filter(function (col, idx) { return dataTable.column(idx).visible(); })
                            .map(function (col) { return col.sName; })
                            .filter(function (name) { return !!name; });
                        if (requestedFields.length > 0) {
                            localStorage.setItem('GrantApplications_RequestedFields', JSON.stringify(requestedFields));
                        }
                    } catch { /* DataTable not yet fully initialised */ }
                }
                if (!requestedFields || requestedFields.length === 0) {
                    try {
                        const saved = localStorage.getItem('GrantApplications_RequestedFields');
                        if (saved) requestedFields = JSON.parse(saved);
                    } catch { }
                }
                if (!requestedFields || requestedFields.length === 0) {
                    requestedFields = defaultVisibleColumns;
                }
                return {
                    submittedFromDate: grantTableFilters.submittedFromDate,
                    submittedToDate: grantTableFilters.submittedToDate,
                    requestedFields: requestedFields
                };
            },
            responseCallback,
            actionButtons,
            deferRender: true,
            serverSideEnabled: false,
            pagingEnabled: true,
            reorderEnabled: true,
            fixedHeaders: true,
            languageSetValues,
            dataTableName: 'GrantApplicationsTable',
            dynamicButtonContainerId: 'dynamicButtonContainerId',
            onStateSaveParams: function (settings, data) {
                data.customFilters = {
                    searchValue: UIElements.searchField.val() || '',
                    quickDateRange: UIElements.quickDateRange.val(),
                    submittedFromDate: UIElements.submittedFromInput.val(),
                    submittedToDate: UIElements.submittedToInput.val()
                };
            },
            onStateLoadParams: function (settings, data) {
                if (!initialLoad) {
                    // Mark that a state restore is in progress so column-visibility.dt
                    // events during restore don't trigger premature intermediate reloads.
                    isRestoringState = true;
                    if (data?.customFilters) {
                        restoreCustomFilters(data.customFilters);
                    }
                }
            },
            onStateLoaded: function (dtApi, data) {
                // This needs to only reload when clicking on the load state not on initial page load
                // Otherwise it duplicates the data
                if (!initialLoad) {
                    // All column-visibility changes are applied by this point.
                    // Clear the flag and fire a single reload with the correct column set.
                    isRestoringState = false;
                    dtApi.ajax.reload(null, false);
                }
                initialLoad = false; // Reset flag after use
            },
            enableContextMenu: true,
            contextMenuActionsSelector: '[data-selector="applications-table-actions"]',
            contextMenuRowUrl: row => row?.id
                ? `/GrantApplications/Details?ApplicationId=${encodeURIComponent(row.id)}`
                : null
        });

        dataTable.on('select', function (e, dt, type, indexes) {

            if (indexes?.length) {
                indexes.forEach(index => {
                    $("#row_" + index).prop("checked", true);
                    if ($(".chkbox:checked").length == $(".chkbox").length) {
                        $(".select-all-applications").prop("checked", true);
                    }
                    selectApplication(type, index, 'select_application');
                });
            }

        });

        dataTable.on('deselect', function (e, dt, type, indexes) {
            if (indexes?.length) {
                indexes.forEach(index => {
                    selectApplication(type, index, 'deselect_application');
                    $("#row_" + index).prop("checked", false);
                    if ($(".chkbox:checked").length != $(".chkbox").length) {
                        $(".select-all-applications").prop("checked", false);
                    }
                });
            }
        });

        dataTable.on('column-visibility.dt', function (e, settings, columnIdx) {
            try {
                const cols = dataTable.settings()[0].aoColumns;
                const visibleFields = cols
                    .filter(function (col, idx) { return dataTable.column(idx).visible(); })
                    .map(function (col) { return col.sName; })
                    .filter(function (name) { return !!name; });
                if (visibleFields.length > 0) {
                    localStorage.setItem('GrantApplications_RequestedFields', JSON.stringify(visibleFields));
                }
                // Only debounce on manual. During a saved-view restore, isRestoringState
                // is true and onStateLoaded fires a single authoritative reload  after all columns are applied
                if (!isRestoringState && cols[columnIdx]?.refreshData) {
                    clearTimeout(refreshDataTimeout);
                    refreshDataTimeout = setTimeout(function () {
                        dataTable.ajax.reload(null, false);
                    }, 300);
                }
            } catch { }
        });
    }

    $('#search').on('input', function () {
        dataTable.search($(this).val()).draw();
    });

    //For savedStates
    // Initialize button styling
    $('.grp-savedStates').closest('.btn-group').addClass('cstm-save-view');

    // Update button text based to Save Views
    function updateSavedStatesButtonText() {
        $('.grp-savedStates').html('<i class="fa-regular fa-bookmark" aria-hidden="true"></i> Save View');
    }

    dataTable.on('stateRestore-change', updateSavedStatesButtonText);
    updateSavedStatesButtonText();

    // Helper function to restore custom filters when loading table views.
    function restoreCustomFilters(filters) {
        UIElements.searchField.val(filters.searchValue || '');

        let quickRange = filters.quickDateRange || defaultQuickDateRange;
        let isCustomRange = filters.quickDateRange === 'custom';

        let range = isCustomRange
            ? {
                fromDate: filters.submittedFromDate || '',
                toDate: filters.submittedToDate || ''
            }
            : getDateRange(quickRange);

        if ((isCustomRange && !validateDateRange(range.fromDate, range.toDate)) ||
            (!isCustomRange && !range)) {
            quickRange = defaultQuickDateRange;
            range = getDateRange(quickRange);
        }

        setDateRangeFilters(quickRange, range);
        setDateRangeLocalStorage(quickRange, range);
        toggleCustomDateInputs(quickRange === 'custom');
    }


    function selectApplication(type, indexes, action) {
        if (type === 'row') {
            let data = dataTable.row(indexes).data();
            PubSub.publish(action, data);
        }
    }

    function getColumns() {
        let columnIndex = 1;
        const sortedColumns = [
            getSelectColumn('Select Application', 'rowCount', 'applications'),
            getApplicantNameColumn(columnIndex++),
            getApplicationNumberColumn(columnIndex++),
            getCategoryColumn(columnIndex++),
            getSubmissionDateColumn(columnIndex++),
            getProjectNameColumn(columnIndex++),
            getSectorColumn(columnIndex++),
            getSubSectorColumn(columnIndex++),
            getTotalProjectBudgetColumn(columnIndex++),
            getAssigneesColumn(columnIndex++),
            getStatusColumn(columnIndex++),
            getExternalStatusVisibilityColumn(columnIndex++),
            getExternalStatusColumn(columnIndex++),
            getPublishedStatusColumn(columnIndex++),
            getRequestedAmountColumn(columnIndex++),
            getApprovedAmountColumn(columnIndex++),
            getEconomicRegionColumn(columnIndex++),
            getRegionalDistrictColumn(columnIndex++),
            getCommunityColumn(columnIndex++),
            getOrganizationNumberColumn(columnIndex++),
            getOrgBookStatusColumn(columnIndex++),
            getProjectStartDateColumn(columnIndex++),
            getProjectEndDateColumn(columnIndex++),
            getProjectedFundingTotalColumn(columnIndex++),
            getTotalProjectBudgetPercentageColumn(columnIndex++),
            getTotalPaidAmountColumn(columnIndex++),
            getElectoralDistrictColumn(columnIndex++),
            getApplicantElectoralDistrictColumn(columnIndex++),
            getForestryOrNonForestryColumn(columnIndex++),
            getForestryFocusColumn(columnIndex++),
            getAcquisitionColumn(columnIndex++),
            getCityColumn(columnIndex++),
            getCommunityPopulationColumn(columnIndex++),
            getLikelihoodOfFundingColumn(columnIndex++),
            getSubStatusColumn(columnIndex++),
            getTagsColumn(columnIndex++),
            getTotalScoreColumn(columnIndex++),
            getAssessmentResultColumn(columnIndex++),
            getRecommendedAmountColumn(columnIndex++),
            getDueDateColumn(columnIndex++),
            getOwnerColumn(columnIndex++),
            getDecisionDateColumn(columnIndex++),
            getProjectSummaryColumn(columnIndex++),
            getOrganizationTypeColumn(columnIndex++),
            getOrganizationNameColumn(columnIndex++),
            getBusinessNumberColumn(columnIndex++),
            getApproxNumberOfEmployeesColumn(columnIndex++),
            getDueDiligenceStatusColumn(columnIndex++),
            getDeclineRationaleColumn(columnIndex++),
            getContactNameColumn(columnIndex++),
            getContactTitleColumn(columnIndex++),
            getContactEmailColumn(columnIndex++),
            getContactBusinessPhoneColumn(columnIndex++),
            getContactCellPhoneColumn(columnIndex++),
            getContactTypeColumn(columnIndex++),
            getSectorSubSectorIndustryDescColumn(columnIndex++),
            getContact2NameColumn(columnIndex++),
            getContact2TitleColumn(columnIndex++),
            getContact2EmailColumn(columnIndex++),
            getContact2BusinessPhoneColumn(columnIndex++),
            getContact2CellPhoneColumn(columnIndex++),
            getContact2TypeColumn(columnIndex++),            
            getPlaceColumn(columnIndex++),
            getRiskRankingColumn(columnIndex++),
            getNotesColumn(columnIndex++),
            getRedStopColumn(columnIndex++),
            getIndigenousColumn(columnIndex++),
            getFyeDayColumn(columnIndex++),
            getFyeMonthColumn(columnIndex++),
            getApplicantIdColumn(columnIndex++),
            getPayoutColumn(columnIndex++),
            getNonRegisteredOrganizationNameColumn(columnIndex++),
            getUnityApplicationIdColumn(columnIndex++),
            getLinkRelationshipType(columnIndex++),
        ].map((column) => ({ ...column, targets: [column.index] }))
            .sort((a, b) => a.index - b.index);
        return sortedColumns;
    }

    function getApplicantNameColumn(columnIndex) {
        return {
            title: 'Applicant Name',
            data: 'applicant.applicantName',
            name: 'applicantName',
            className: 'data-table-header',
            index: columnIndex,
            render: function(data, type, row) {
                let applicantName = (typeof data !== 'string' || data.trim() === '') ? 'Applicant Name' : data;

                if (type !== 'display') {
                    return applicantName;
                }

                const safeApplicantName = dtTextRenderer.display(applicantName);

                if (canViewApplicants) {
                    const applicantId = row?.applicant?.id;
                    const isGuid = applicantId && guidPattern.test(applicantId);

                    if (isGuid) {
                        return `<a href="/GrantApplicants/Details?ApplicantId=${encodeURIComponent(applicantId)}">${safeApplicantName}</a>`;
                    }

                    return safeApplicantName;
                }

                return applicantName;
            },
        }
    }

    function getApplicationNumberColumn(columnIndex) {
        return {
            title: 'Submission #',
            data: 'referenceNo',
            name: 'referenceNo',
            className: 'data-table-header text-nowrap',
            render: function (data, type, row) {
                if (type !== 'display') return data ?? '';
                return `<a href="/GrantApplications/Details?ApplicationId=${row.id}">${data}</a>`;
            },
            index: columnIndex
        }
    }

    function getCategoryColumn(columnIndex) {
        return {
            title: 'Category',
            data: 'category',
            name: 'category',
            className: 'data-table-header',
            index: columnIndex
        }
    }

    function getSubmissionDateColumn(columnIndex) {
        return {
            title: l('SubmissionDate'),
            data: 'submissionDate',
            name: 'submissionDate',
            className: 'data-table-header',
            index: columnIndex,
            render: function (data, type) {
                return DateUtils.formatUtcDateToLocal(data, type);
            }
        };
    }

    function getProjectNameColumn(columnIndex) {
        return {
            title: 'Project Name',
            data: 'projectName',
            name: 'projectName',
            className: 'data-table-header',
            index: columnIndex
        }
    }

    function getSectorColumn(columnIndex) {
        return {
            title: 'Sector',
            name: 'sector',
            data: 'applicant.sector',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getSubSectorColumn(columnIndex) {
        return {
            title: 'SubSector',
            name: 'subsector',
            data: 'applicant.subSector',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getTotalProjectBudgetColumn(columnIndex) {
        return {
            title: 'Total Project Budget',
            name: 'totalProjectBudget',
            data: 'totalProjectBudget',
            className: 'data-table-header currency-display',
            render: function (data) {
                return formatter.format(data);
            },
            index: columnIndex
        }
    }

    function getAssigneesColumn(columnIndex) {
        return {
            title: l('Assignee'),
            data: 'assignees',
            name: 'assignees',
            className: 'dt-editable',
            refreshData: true,
            render: function (data, type, row) {
                let displayText = ' ';

                if (data?.length === 1) {
                    displayText = type === 'fullName' ? getNames(data) : (data[0].fullName + getDutyText(data[0]));
                } else if (data?.length > 1) {
                    displayText = getNames(data);
                }

                if (type !== 'display') return displayText.trim();

                const tooltipText = data?.length ? getNames(data) : '';
                return `<span class="d-flex align-items-center dt-select-assignees">
                               
                                <span class="ps-2 flex-fill" data-toggle="tooltip" title="`
                    + tooltipText + '">' + displayText + '</span>' +
                    `</span>`;
            },
            index: columnIndex
        }
    }

    function getStatusColumn(columnIndex) {
        return {
            title: l('GrantApplicationStatus'),
            data: 'status',
            name: 'status',
            className: 'data-table-header',
            index: columnIndex
        }
    }

    function getExternalStatusVisibilityColumn(columnIndex) {
        return {
            title: l('ExternalStatusVisibility'),
            data: 'externalStatusVisibility',
            name: 'externalStatusVisibility',
            className: 'data-table-header',
            render: function (data) {
                return data ? 'Published' : 'Unpublished';
            },
            index: columnIndex
        }
    }

    function getExternalStatusColumn(columnIndex) {
        return {
            title: l('ExternalStatus'),
            data: 'externalStatus',
            name: 'externalStatus',
            className: 'data-table-header',
            index: columnIndex,
            render: function (data, type) {
                const value = data ?? '';
                return type === 'display' ? dtTextRenderer.display(value) : value;
            }
        }
    }

    function getPublishedStatusColumn(columnIndex) {
        return {
            title: l('PublishedStatus'),
            data: 'publishedStatus',
            name: 'publishedStatus',
            className: 'data-table-header',
            index: columnIndex,
            render: function (data, type) {
                const value = data ?? '';
                return type === 'display' ? dtTextRenderer.display(value) : value;
            }
        }
    }

    function getRequestedAmountColumn(columnIndex) {
        return {
            title: l('RequestedAmount'),
            data: 'requestedAmount',
            name: 'requestedAmount',
            className: 'data-table-header currency-display',
            render: function (data) {
                return formatter.format(data);
            },
            index: columnIndex
        }
    }

    function getApprovedAmountColumn(columnIndex) {
        return {
            title: 'Approved Amount',
            name: 'approvedAmount',
            data: 'approvedAmount',
            className: 'data-table-header currency-display',
            render: function (data) {
                return formatter.format(data);
            },
            index: columnIndex
        }
    }

    function getEconomicRegionColumn(columnIndex) {
        return {
            title: 'Economic Region',
            name: 'economicRegion',
            data: 'economicRegion',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getRegionalDistrictColumn(columnIndex) {
        return {
            title: 'Regional District',
            name: 'regionalDistrict',
            data: 'regionalDistrict',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getCommunityColumn(columnIndex) {
        return {
            title: 'Community',
            name: 'community',
            data: 'community',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getOrganizationNumberColumn(columnIndex) {
        return {
            title: l('ApplicantInfoView:ApplicantInfo.OrgNumber'),
            name: 'orgNumber',
            data: 'applicant.orgNumber',
            className: 'data-table-header',
            visible: false,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getOrgBookStatusColumn(columnIndex) {
        return {
            title: 'Org Book Status',
            name: 'orgBookStatus',
            data: 'applicant.orgStatus',
            className: 'data-table-header',
            render: function (data) {
                if (data != null && data == 'ACTIVE') {
                    return 'Active';
                } else if (data != null && data == 'HISTORICAL') {
                    return 'Historical';
                } else {
                    return data ?? '';
                }
            },
            index: columnIndex
        }
    }

    function getProjectStartDateColumn(columnIndex) {
        return {
            title: 'Project Start Date',
            name: 'projectStartDate',
            data: 'projectStartDate',
            className: 'data-table-header',
            render: function (data, type) {
                return DateUtils.formatDate(data, type);
            },
            index: columnIndex
        }
    }

    function getProjectEndDateColumn(columnIndex) {
        return {
            title: 'Project End Date',
            name: 'projectEndDate',
            data: 'projectEndDate',
            className: 'data-table-header',
            render: function (data, type) {
                return DateUtils.formatDate(data, type);
            },
            index: columnIndex
        }
    }

    function getProjectedFundingTotalColumn(columnIndex) {
        return {
            title: 'Projected Funding Total',
            name: 'projectFundingTotal',
            data: 'projectFundingTotal',
            className: 'data-table-header currency-display',
            render: function (data) {
                return formatter.format(data) ?? '';
            },
            index: columnIndex
        }
    }

    function getTotalProjectBudgetPercentageColumn(columnIndex) {
        return {
            title: '% of Total Project Budget',
            name: 'percentageTotalProjectBudget',
            data: 'percentageTotalProjectBudget',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getTotalPaidAmountColumn(columnIndex) {
        return {
            title: 'Total Paid Amount $',
            name: 'totalPaidAmount',
            data: 'paymentInfo',
            className: 'data-table-header currency-display',
            render: function (data) {
                let totalPaid = data?.totalPaid ?? '';
                return formatter.format(totalPaid);
            },
            index: columnIndex
        }
    }

    function getElectoralDistrictColumn(columnIndex) {
        return {
            title: 'Project Electoral District',
            name: 'electoralDistrict',
            data: 'electoralDistrict',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getApplicantElectoralDistrictColumn(columnIndex) {
        return {
            title: 'Applicant Electoral District',
            name: 'applicantElectoralDistrict',
            data: 'applicantElectoralDistrict',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getForestryOrNonForestryColumn(columnIndex) {
        return {
            title: 'Forestry or Non-Forestry',
            name: 'forestryOrNonForestry',
            data: 'forestry',
            className: 'data-table-header',
            render: function (data) {
                if (data != null)
                    return data == 'FORESTRY' ? 'Forestry' : 'Non Forestry';
                else
                    return '';
            },
            index: columnIndex
        }
    }

    function getForestryFocusColumn(columnIndex) {
        return {
            title: 'Forestry Focus',
            name: 'forestryFocus',
            data: 'forestryFocus',
            className: 'data-table-header',
            render: function (data) {

                if (data) {
                    if (data == 'PRIMARY') {
                        return 'Primary processing'
                    }
                    else if (data == 'SECONDARY') {
                        return 'Secondary/Value-Added/Not Mass Timber'
                    } else if (data == 'MASS_TIMBER') {
                        return 'Mass Timber';
                    } else if (data != '') {
                        return data;
                    } else {
                        return '';
                    }
                }
                else {
                    return '';
                }

            },
            index: columnIndex
        }
    }

    function getAcquisitionColumn(columnIndex) {
        return {
            title: 'Acquisition',
            name: 'acquisition',
            data: 'acquisition',
            className: 'data-table-header',
            render: function (data) {

                if (data) {
                    return titleCase(data);
                }
                else {
                    return '';
                }

            },
            index: columnIndex
        }
    }

    function getCityColumn(columnIndex) {
        return {
            title: 'City',
            name: 'city',
            data: 'city',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';

            },
            index: columnIndex
        }
    }

    function getCommunityPopulationColumn(columnIndex) {
        return {
            title: 'Community Population',
            name: 'communityPopulation',
            data: 'communityPopulation',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getLikelihoodOfFundingColumn(columnIndex) {
        return {
            title: 'Likelihood of Funding',
            name: 'likelihoodOfFunding',
            data: 'likelihoodOfFunding',
            className: 'data-table-header',
            render: function (data) {
                if (data != null) {
                    return titleCase(data);
                }
                else {
                    return '';
                }
            },
            index: columnIndex
        }
    }

    function getSubStatusColumn(columnIndex) {
        return {
            title: 'Sub-Status',
            name: 'subStatusDisplayValue',
            data: 'subStatusDisplayValue',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getTagsColumn(columnIndex) {
        return {
            title: 'Tags',
            name: 'applicationTag',
            data: 'applicationTag',
            className: '',
            refreshData: true,
            render: function (data) {
                return data
                    .filter(x => x?.tag?.name)
                    .map(x => x.tag.name)
                    .join(', ');
            },
            index: columnIndex
        }
    }

    function getTotalScoreColumn(columnIndex) {
        return {
            title: 'Total Score',
            name: 'totalScore',
            data: 'totalScore',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getAssessmentResultColumn(columnIndex) {
        return {
            title: 'Assessment Result',
            name: 'assessmentResult',
            data: 'assessmentResultStatus',
            className: 'data-table-header',
            render: function (data) {
                if (data != null) {
                    return titleCase(data);
                }
                else {
                    return '';
                }
            },
            index: columnIndex
        }
    }

    function getRecommendedAmountColumn(columnIndex) {
        return {
            title: 'Recommended Amount',
            name: 'recommendedAmount',
            data: 'recommendedAmount',
            className: 'data-table-header currency-display',
            render: function (data) {
                return formatter.format(data) ?? '';
            },
            index: columnIndex
        }
    }

    function getDueDateColumn(columnIndex) {
        return {
            title: 'Due Date',
            name: 'dueDate',
            data: 'dueDate',
            className: 'data-table-header',
            render: function (data, type) {
                return DateUtils.formatDate(data, type);
            },
            index: columnIndex
        }
    }

    function getOwnerColumn(columnIndex) {
        return {
            title: 'Owner',
            name: 'Owner',
            data: 'owner',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data != null ? data.fullName : '';
            },
            index: columnIndex
        }
    }

    function getDecisionDateColumn(columnIndex) {
        return {
            title: 'Decision Date',
            name: 'finalDecisionDate',
            data: 'finalDecisionDate',
            className: 'data-table-header',
            render: function (data, type) {
                return DateUtils.formatDate(data, type);
            },
            index: columnIndex
        }
    }

    function getProjectSummaryColumn(columnIndex) {
        return {
            title: 'Project Summary',
            name: 'projectSummary',
            data: 'projectSummary',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getOrganizationTypeColumn(columnIndex) {
        return {
            title: 'Organization Type',
            name: 'organizationType',
            data: 'organizationType',
            className: 'data-table-header',
            render: function (data) {
                return getFullType(data) ?? '';
            },
            index: columnIndex
        }
    }

    function getOrganizationNameColumn(columnIndex) {
        return {
            title: l('Summary:Application.OrganizationName'),
            name: 'organizationName',
            data: 'organizationName',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getBusinessNumberColumn(columnIndex) {
        return {
            title: l('Summary:Application.BusinessNumber'),
            name: 'businessNumber',
            data: 'applicant.businessNumber',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getApproxNumberOfEmployeesColumn(columnIndex) {
        return {
            title: l('Summary:Application.ApproxNumberOfEmployees'),
            name: 'approxNumberOfEmployees',
            data: 'applicant.approxNumberOfEmployees',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getNonRegisteredOrganizationNameColumn(columnIndex) {
        return {
            title: l('Summary:Application.NonRegOrgName'),
            name: 'nonRegOrgName',
            data: 'nonRegOrgName',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getUnityApplicationIdColumn(columnIndex) {
        return {
            title: 'Unity Application ID',
            name: 'unityApplicationId',
            data: 'unityApplicationId',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getLinkRelationshipType(columnIndex) {
        return {
            title: 'Link Types',
            name: 'applicationLinks',
            data: 'applicationLinks',
            className: 'data-table-header',
            refreshData: true,
            render: function (data, type) {
                if (type !== 'display' && type !== 'fullName') {
                    return (data || []).filter(x => x?.linkType).map(x => x.linkType).join(', ');
                }
                const linkNames = Array.from(new Set((data || [])
                    .filter(x => x?.linkType)
                    .map(x => {
                        // If this app has child links, display it as a parent (and vice versa) in the Application List.
                        // Not elegant but avoids additional database queries
                        if (x.linkType === "Parent") return "Child";
                        else if (x.linkType === "Child") return "Parent";
                        else return x.linkType;
                    })
                    .sort((a, b) => a.localeCompare(b))));
                return linkNames.join(', ');
            },
            index: columnIndex
        }
    }
    function getDueDiligenceStatusColumn(columnIndex) {
        return {
            title: 'Due Diligence Status',
            name: 'dueDiligenceStatus',
            data: 'dueDiligenceStatus',
            className: 'data-table-header',
            render: function (data) {
                return titleCase(data ?? '') ?? '';
            },
            index: columnIndex
        }
    }

    function getDeclineRationaleColumn(columnIndex) {
        return {
            title: 'Decline Rationale',
            name: 'declineRationale',
            data: 'declineRational',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getContactTypeColumn(columnIndex) {
        return {
            title: 'Contact Type',
            name: 'contactType',
            data: 'contactType',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getContactNameColumn(columnIndex) {
        return {
            title: 'Contact Full Name',
            name: 'contactName',
            data: 'contactName',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContactTitleColumn(columnIndex) {
        return {
            title: 'Contact Title',
            name: 'contactTitle',
            data: 'contactTitle',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContactEmailColumn(columnIndex) {
        return {
            title: 'Contact Email',
            name: 'contactEmail',
            data: 'contactEmail',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContactBusinessPhoneColumn(columnIndex) {
        return {
            title: 'Contact Business Phone',
            name: 'contactBusinessPhone',
            data: 'contactBusinessPhone',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContactCellPhoneColumn(columnIndex) {
        return {
            title: 'Contact Cell Phone',
            name: 'contactCellPhone',
            data: 'contactCellPhone',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getSectorSubSectorIndustryDescColumn(columnIndex) {
        return {
            title: 'Other Sector/Sub/Industry Description',
            name: 'sectorSubSectorIndustryDesc',
            data: 'applicant.sectorSubSectorIndustryDesc',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getContact2TypeColumn(columnIndex) {
        return {
            title: 'Contact 2 Type',
            name: 'contact2Type',
            data: 'contact2Type',
            className: 'data-table-header',
            refreshData: true,
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getContact2NameColumn(columnIndex) {
        return {
            title: 'Contact 2 Name',
            name: 'contact2Name',
            data: 'contact2Name',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContact2TitleColumn(columnIndex) {
        return {
            title: 'Contact 2 Title',
            name: 'contact2Title',
            data: 'contact2Title',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContact2EmailColumn(columnIndex) {
        return {
            title: 'Contact 2 Email',
            name: 'contact2Email',
            data: 'contact2Email',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContact2BusinessPhoneColumn(columnIndex) {
        return {
            title: 'Contact 2 Business Phone',
            name: 'contact2BusinessPhone',
            data: 'contact2BusinessPhone',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getContact2CellPhoneColumn(columnIndex) {
        return {
            title: 'Contact 2 Cell Phone',
            name: 'contact2CellPhone',
            data: 'contact2CellPhone',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }
    function getPlaceColumn(columnIndex) {
        return {
            title: 'Place',
            name: 'place',
            data: 'place',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getRiskRankingColumn(columnIndex) {
        return {
            title: 'Risk Ranking',
            name: 'riskranking',
            data: 'riskRanking',
            className: 'data-table-header',
            render: function (data) {
                return titleCase(data ?? '') ?? '';
            },
            index: columnIndex
        }
    }

    function getNotesColumn(columnIndex) {
        return {
            title: 'Notes',
            name: 'notes',
            data: 'notes',
            className: 'data-table-header multi-line',
            width: "20rem",
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getRedStopColumn(columnIndex) {
        return {
            title: 'Red-Stop',
            name: 'redstop',
            data: 'applicant.redStop',
            className: 'data-table-header',
            render: function (data) {
                return convertToYesNo(data);
            },
            index: columnIndex
        }
    }

    function getIndigenousColumn(columnIndex) {
        return {
            title: 'Indigenous',
            name: 'indigenous',
            data: 'applicant.indigenousOrgInd',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getFyeDayColumn(columnIndex) {
        return {
            title: 'FYE Day',
            name: 'fyeDay',
            data: 'applicant.fiscalDay',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getFyeMonthColumn(columnIndex) {
        return {
            title: 'FYE Month',
            name: 'fyeMonth',
            data: 'applicant.fiscalMonth',
            className: 'data-table-header',
            render: function (data) {
                if (data) {
                    return titleCase(data);
                }
                else {
                    return '';
                }
            },
            index: columnIndex
        }
    }

    function getApplicantIdColumn(columnIndex) {
        return {
            title: 'Applicant Id',
            name: 'applicantId',
            data: 'applicant.unityApplicantId',
            className: 'data-table-header',
            render: function (data) {
                return data ?? '';
            },
            index: columnIndex
        }
    }

    function getPayoutColumn(columnIndex) {
        return {
            title: 'Payout',
            name: 'paymentInfo',
            data: 'paymentInfo',
            className: 'data-table-header',
            render: function (data) {
                return payoutDefinition(data?.approvedAmount ?? 0, data?.totalPaid ?? 0);
            },
            index: columnIndex
        }
    }
    function getDutyText(data) {
        return data.duty ? (" [" + data.duty + "]") : '';
    }

    const _companyTypeMap = new Map([
        ['BC', 'BC Company'],
        ['CP', 'Cooperative'],
        ['GP', 'General Partnership'],
        ['S', 'Society'],
        ['SP', 'Sole Proprietorship'],
        ['A', 'Extraprovincial Company'],
        ['B', 'Extraprovincial'],
        ['BEN', 'Benefit Company'],
        ['C', 'Continuation In'],
        ['CC', 'BC Community Contribution Company'],
        ['CS', 'Continued In Society'],
        ['CUL', 'Continuation In as a BC ULC'],
        ['EPR', 'Extraprovincial Registration'],
        ['FI', 'Financial Institution'],
        ['FOR', 'Foreign Registration'],
        ['LIB', 'Public Library Association'],
        ['LIC', 'Licensed (Extra-Pro)'],
        ['LL', 'Limited Liability Partnership'],
        ['LLC', 'Limited Liability Company'],
        ['LP', 'Limited Partnership'],
        ['MF', 'Miscellaneous Firm'],
        ['PA', 'Private Act'],
        ['PAR', 'Parish'],
        ['QA', 'CO 1860'],
        ['QB', 'CO 1862'],
        ['QC', 'CO 1878'],
        ['QD', 'CO 1890'],
        ['QE', 'CO 1897'],
        ['REG', 'Registraton (Extra-pro)'],
        ['ULC', 'BC Unlimited Liability Company'],
        ['XCP', 'Extraprovincial Cooperative'],
        ['XL', 'Extrapro Limited Liability Partnership'],
        ['XP', 'Extraprovincial Limited Partnership'],
        ['XS', 'Extraprovincial Society']
    ]);

    function getFullType(code) {
        return _companyTypeMap.get(code) ?? 'Unknown';
    }


    PubSub.subscribe(
        'refresh_application_list',
        (msg, data) => {
            dataTable.ajax.reload(null, false);
            $(".select-all-applications").prop("checked", false);
            PubSub.publish('clear_selected_application');
        }
    );

    function getNames(data) {
        return data.map(d => d.fullName + getDutyText(d)).join(', ');
    }
    const _titleCaseCache = new Map();
    function titleCase(str) {
        //This funciton is currently called by 6 columns, all of which are status types or predetermined values
        //Caching the results in this case is to improve large data table loads while we're in client side.
        //Columns: likelihoodOfFunding, assessmentResult, riskRanking, acquisition, fyeMonth, dueDiligenceStatus
        if (_titleCaseCache.has(str)) return _titleCaseCache.get(str);
        const result = str.toLowerCase().split(' ').map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
        _titleCaseCache.set(str, result);
        return result;
    }

    function convertToYesNo(str) {
        switch (str) {
            case true:
                return "Yes";
            case false:
                return "No";
            default:
                return '';
        }
    }

    $('.select-all-applications').click(function () {
        if ($(this).is(':checked')) {
            dataTable.rows({ 'page': 'current' }).select();
        }
        else {
            dataTable.rows({ 'page': 'current' }).deselect();
        }
    });


    /* Fix when selecting option 'Other Sector/Sub/Industry Description' in the dropdown column list */
    $(document).on('click', '.dt-button-collection .buttons-columnVisibilitynull span', function () {
        if ($(this).text().trim() === 'Other Sector/Sub/Industry Description') {
            // Add a custom class to the open dropdown
            $('.dt-button-collection').addClass('shift-left');
        } else {
            // Optionally remove the class if another button is clicked
            $('.dt-button-collection').removeClass('shift-left');
        }
    });

    $(document).on('click', function (e) {
        if (!$(e.target).closest('.dt-button-collection').length) {
            $('.dt-button-collection').removeClass('shift-left');
        }
    });

});
function payoutDefinition(approvedAmount, totalPaid) {
    if ((approvedAmount > 0 && totalPaid > 0) && (approvedAmount  === totalPaid)) {
        return 'Fully Paid';
    } else if (totalPaid === 0) {
        return '';
    } else {
        return 'Partially Paid';
    }
}