$(function () {
    const nullPlaceholder = '—';
    const formatter = typeof createNumberFormatter === 'function' ? createNumberFormatter() : null;
    const formatCurrency = (val) => formatter ? formatter.format(val) : (val ?? nullPlaceholder);

    // ── Save button / dirty tracking ──────────────────────────────────────────
    const form = $('#ApplicantHistoryNotesForm');
    const saveBtn = $('#saveApplicantHistoryBtn');
    let zoneForm = null;

    if (form.length && saveBtn.length && typeof UnityZoneForm === 'function') {
        zoneForm = new UnityZoneForm(form, {
            saveButtonSelector: '#saveApplicantHistoryBtn',
            trackerKey: 'applicant-history-notes',
            trackerLabel: abp.localization.getResource('GrantManager')('FormTracker:Section.HistoryNotes')
        });
        zoneForm.init();
    }

    const persistableFields = new Set([
        'FundingHistoryComments',
        'IssueTrackingComments',
        'AuditComments',
        'ReportsComments'
    ]);

    saveBtn.on('click', function (e) {
        e.preventDefault();
        if (!zoneForm || zoneForm.modifiedFields.size === 0) return;

        const applicantId = $('#ApplicantHistory_ApplicantId').val();
        if (!applicantId) {
            abp.notify.warn('Applicant identifier is missing.');
            return;
        }

        const payload = buildPartialNotesPayload();
        if (!payload) {
            return;
        }

        zoneForm.setSaving(true);
        unity.grantManager.applicantProfile.applicantHistory
            .saveNotes(applicantId, payload)
            .done(function () {
                abp.notify.success('History notes saved.');
                zoneForm.resetTracking();
            })
            .fail(function () {
                abp.notify.error('Failed to save history notes.');
                zoneForm.setSaving(false);
            });
    });

    function buildPartialNotesPayload() {
        if (!zoneForm) {
            return null;
        }

        const modifiedFields = Array
            .from(zoneForm.modifiedFields ?? [])
            .map(field => field.split('.').pop() ?? field)
            .filter(field => persistableFields.has(field));

        if (modifiedFields.length === 0) {
            return null;
        }

        const data = { modifiedFields };

        modifiedFields.forEach(fieldName => {
            const $input = form.find(`[name="${fieldName}"]`).first();
            if ($input.length === 0) {
                return;
            }

            const rawValue = $input.val();
            let fieldValue;
            if (typeof rawValue === 'string') {
                fieldValue = rawValue.trim() === '' ? null : rawValue;
            } else {
                fieldValue = rawValue;
            }
            data[fieldName.charAt(0).toLowerCase() + fieldName.slice(1)] = fieldValue;
        });

        return data;
    }

    // ── Column definitions ────────────────────────────────────────────────────

    function getFundingHistoryColumns() {
        return [
            { title: 'Grant Category', data: 'grantCategory', name: 'grantCategory', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            { title: 'Funding Year', data: 'fundingYear', name: 'fundingYear', className: 'data-table-header', width: '80px', render: (d) => d ?? nullPlaceholder },
            { title: 'Renewed Funding', data: 'renewedFunding', name: 'renewedFunding', className: 'data-table-header', width: '110px', render: (d) => d === true ? 'Yes' : 'No' },
            { title: 'Approved Amount', data: 'approvedAmount', name: 'approvedAmount', className: 'data-table-header currency-display', render: (d) => formatCurrency(d) },
            { title: 'One-Time Consideration', data: 'oneTimeConsideration', name: 'oneTimeConsideration', className: 'data-table-header currency-display', render: (d) => formatCurrency(d) },
            { title: 'Reconsideration Amount', data: 'reconsiderationAmount', name: 'reconsiderationAmount', className: 'data-table-header currency-display', render: (d) => formatCurrency(d) },            
            { title: 'Total Grant Amount', data: 'totalGrantAmount', name: 'totalGrantAmount', className: 'data-table-header currency-display', render: (d) => formatCurrency(d) },
            {
                title: 'Paid Date', data: 'paidDate', name: 'paidDate', className: 'data-table-header', width: '90px',
                createdCell: function (td) { $(td).css('min-width', '90px'); },
                render: function (d) {
                    if (!d) return nullPlaceholder;
                    try {
                        return luxon.DateTime.fromISO(d, {
                            locale: abp.localization.currentCulture.name,
                        }).toUTC().toLocaleString();
                    } catch (e) { console.warn('Paid date parse error:', e); return d; }
                }
            },
            {
                title: 'Notes', data: 'fundingNotes', name: 'fundingNotes', className: 'data-table-header', width: '200px',
                createdCell: function (td) { $(td).css('min-width', '200px'); },
                render: (d) => d ?? nullPlaceholder
            },
            {
                title: 'Actions', data: null, name: 'actions', orderable: false, className: 'data-table-header', width: '70px',
                render: function (data, type, row) {
                    let $wrapper = $('<div>').addClass('d-flex align-items-center gap-2');

                    let $editBtn = $('<button>')
                        .addClass('btn btn-sm edit-button px-0 funding-edit-btn')
                        .attr({ 'type': 'button', 'aria-label': 'Edit', 'title': 'Edit' })
                        .append($('<i>').addClass('fa-solid fa-pencil'));

                    let $deleteBtn = $('<button>')
                        .addClass('btn btn-link p-0 funding-delete-btn')
                        .attr({ 'type': 'button', 'title': 'Delete Funding History', 'data-id': row.id })
                        .css({ 'color': '#0066cc', 'text-decoration': 'none' })
                        .append($('<i>').addClass('fa-solid fa-xmark'));

                    $wrapper.append($editBtn).append($deleteBtn);
                    return $wrapper.prop('outerHTML');
                }
            }
        ].map(function (col, i) { col.index = i; col.targets = [i]; return col; });
    }

    function getIssueTrackingColumns() {
        return [
            { title: 'Year', data: 'year', name: 'year', className: 'data-table-header', width: '80px', render: (d) => d ?? nullPlaceholder },
            { title: 'Issue Heading', data: 'issueHeading', name: 'issueHeading', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            { title: 'Issue Description', data: 'issueDescription', name: 'issueDescription', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            { title: 'Resolved', data: 'resolved', name: 'resolved', className: 'data-table-header', width: '80px', render: (d) => d === true ? 'Yes' : 'No' },
            {
                title: 'Resolution Note', data: 'resolutionNote', name: 'resolutionNote', className: 'data-table-header', width: '200px',
                createdCell: function (td) { $(td).css('min-width', '200px'); },
                render: (d) => d ?? nullPlaceholder
            },
            {
                title: 'Actions', data: null, name: 'actions', orderable: false, className: 'data-table-header', width: '70px',
                render: function (data, type, row) {
                    let $wrapper = $('<div>').addClass('d-flex align-items-center gap-2');

                    let $editBtn = $('<button>')
                        .addClass('btn btn-sm edit-button px-0 issue-edit-btn')
                        .attr({ 'type': 'button', 'aria-label': 'Edit', 'title': 'Edit' })
                        .append($('<i>').addClass('fa-solid fa-pencil'));

                    let $deleteBtn = $('<button>')
                        .addClass('btn btn-link p-0 issue-delete-btn')
                        .attr({ 'type': 'button', 'title': 'Delete Issue Tracking', 'data-id': row.id })
                        .css({ 'color': '#0066cc', 'text-decoration': 'none' })
                        .append($('<i>').addClass('fa-solid fa-xmark'));

                    $wrapper.append($editBtn).append($deleteBtn);
                    return $wrapper.prop('outerHTML');
                }
            }
        ].map(function (col, i) { col.index = i; col.targets = [i]; return col; });
    }

    function getAuditHistoryColumns() {
        return [
            { title: 'Tracking #', data: 'auditTrackingNumber', name: 'auditTrackingNumber', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            {
                title: 'Audit Date', data: 'auditDate', name: 'auditDate', className: 'data-table-header',
                render: function (d) {
                    if (!d) return nullPlaceholder;
                    try {
                        return luxon.DateTime.fromISO(d, {
                            locale: abp.localization.currentCulture.name,
                        }).toUTC().toLocaleString();
                    } catch (e) { console.warn('Audit date parse error:', e); return d; }
                }
            },
            {
                title: 'Status', data: 'auditStatus', name: 'auditStatus', className: 'data-table-header',
                render: function (d) {
                    if (!d) return nullPlaceholder;
                    return d === 'InProgress' ? 'In Progress' : d;
                }
            },
            { title: "Auditor's Name", data: 'auditorName', name: 'auditorName', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            { title: 'Audit Note', data: 'auditNote', name: 'auditNote', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            {
                title: 'Actions', data: null, name: 'actions', orderable: false, className: 'data-table-header', width: '70px',
                render: function (data, type, row) {
                    let $wrapper = $('<div>').addClass('d-flex align-items-center gap-2');

                    let $editBtn = $('<button>')
                        .addClass('btn btn-sm edit-button px-0 audit-edit-btn')
                        .attr({ 'type': 'button', 'aria-label': 'Edit', 'title': 'Edit' })
                        .append($('<i>').addClass('fa-solid fa-pencil'));

                    let $deleteBtn = $('<button>')
                        .addClass('btn btn-link p-0 audit-delete-btn')
                        .attr({ 'type': 'button', 'title': 'Delete Audit History', 'data-id': row.id })
                        .css({ 'color': '#0066cc', 'text-decoration': 'none' })
                        .append($('<i>').addClass('fa-solid fa-xmark'));

                    $wrapper.append($editBtn).append($deleteBtn);
                    return $wrapper.prop('outerHTML');
                }
            }
        ].map(function (col, i) { col.index = i; col.targets = [i]; return col; });
    }

    function getReportsHistoryColumns() {
        return [
            { title: 'Fiscal Year', data: 'fiscalYear', name: 'fiscalYear', className: 'data-table-header', render: (d) => d ?? nullPlaceholder },
            {
                title: 'Report Date', data: 'reportDate', name: 'reportDate', className: 'data-table-header',
                render: function (d) {
                    if (!d) return nullPlaceholder;
                    try {
                        return luxon.DateTime.fromISO(d, {
                            locale: abp.localization.currentCulture.name,
                        }).toUTC().toLocaleString();
                    } catch (e) { console.warn('Report date parse error:', e); return d; }
                }
            },
            { title: 'Outstanding', data: 'outstanding', name: 'outstanding', className: 'data-table-header', width: '100px', render: (d) => d === true ? 'Yes' : 'No' },
            { title: 'Signed-Off', data: 'signedOff', name: 'signedOff', className: 'data-table-header', width: '100px', render: (d) => d === true ? 'Yes' : 'No' },
            { title: 'Incomplete Report', data: 'incompleteReport', name: 'incompleteReport', className: 'data-table-header', width: '130px', render: (d) => d === true ? 'Yes' : 'No' },
            {
                title: 'Note', data: 'note', name: 'note', className: 'data-table-header', width: '200px',
                createdCell: function (td) { $(td).css('min-width', '200px'); },
                render: (d) => d ?? nullPlaceholder
            },
            {
                title: 'Actions', data: null, name: 'actions', orderable: false, className: 'data-table-header', width: '70px',
                render: function (data, type, row) {
                    let $wrapper = $('<div>').addClass('d-flex align-items-center gap-2');

                    let $editBtn = $('<button>')
                        .addClass('btn btn-sm edit-button px-0 reports-edit-btn')
                        .attr({ 'type': 'button', 'aria-label': 'Edit', 'title': 'Edit' })
                        .append($('<i>').addClass('fa-solid fa-pencil'));

                    let $deleteBtn = $('<button>')
                        .addClass('btn btn-link p-0 reports-delete-btn')
                        .attr({ 'type': 'button', 'title': 'Delete Reports History', 'data-id': row.id })
                        .css({ 'color': '#0066cc', 'text-decoration': 'none' })
                        .append($('<i>').addClass('fa-solid fa-xmark'));

                    $wrapper.append($editBtn).append($deleteBtn);
                    return $wrapper.prop('outerHTML');
                }
            }
        ].map(function (col, i) { col.index = i; col.targets = [i]; return col; });
    }

    // ── Modals ────────────────────────────────────────────────────────────────

    const getApplicantId = () => $('#ApplicantHistory_ApplicantId').val();

    const createFundingModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/CreateFundingHistoryModal');
    const editFundingModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/EditFundingHistoryModal');

    const createIssueModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/CreateIssueTrackingModal');
    const editIssueModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/EditIssueTrackingModal');

    const createAuditModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/CreateAuditHistoryModal');
    const editAuditModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/EditAuditHistoryModal');

    const createReportsModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/CreateReportsHistoryModal');
    const editReportsModal = new abp.ModalManager(abp.appPath + 'ApplicantHistory/EditReportsHistoryModal');

    // ── DataTables ────────────────────────────────────────────────────────────

    const fundingHistoryTable = initializeDataTable({
        dt: $('#FundingHistoryTable'),
        defaultVisibleColumns: ['grantCategory', 'fundingYear', 'renewedFunding', 'approvedAmount', 'reconsiderationAmount', 'oneTimeConsideration', 'totalGrantAmount', 'paidDate', 'fundingNotes', 'actions'],
        listColumns: getFundingHistoryColumns(),
        dataEndpoint: () => unity.grantManager.applicantProfile.applicantHistory.getFundingHistoryList(getApplicantId()),
        data: () => ({}),
        responseCallback: function (r) { return { recordsTotal: r.length, recordsFiltered: r.length, data: r }; },
        actionButtons: [
            {
                text: 'ADD',
                className: 'custom-table-btn flex-none btn btn-secondary',
                action: function () { createFundingModal.open({ applicantId: getApplicantId() }); }
            },
            {
                extend: 'csv',
                text: 'Export',
                className: 'custom-table-btn flex-none btn btn-secondary',
                exportOptions: { columns: ':visible:not(.notexport)' }
            }
        ],
        serverSideEnabled: false,
        pagingEnabled: true,
        persistSearchState: false,
        dataTableName: 'FundingHistoryTable',
        dynamicButtonContainerId: 'fundingHistoryDynamicButtons'
    });

    if (fundingHistoryTable && typeof fundingHistoryTable.externalSearch === 'function') {
        fundingHistoryTable.externalSearch('#funding-history-search', { delay: 300 });
    }

    const issueTrackingTable = initializeDataTable({
        dt: $('#IssueTrackingTable'),
        defaultVisibleColumns: ['year', 'issueHeading', 'issueDescription', 'resolved', 'resolutionNote', 'actions'],
        listColumns: getIssueTrackingColumns(),
        dataEndpoint: () => unity.grantManager.applicantProfile.applicantHistory.getIssueTrackingList(getApplicantId()),
        data: () => ({}),
        responseCallback: function (r) { return { recordsTotal: r.length, recordsFiltered: r.length, data: r }; },
        actionButtons: [
            {
                text: 'ADD',
                className: 'custom-table-btn flex-none btn btn-secondary',
                action: function () { createIssueModal.open({ applicantId: getApplicantId() }); }
            },
            {
                extend: 'csv',
                text: 'Export',
                className: 'custom-table-btn flex-none btn btn-secondary',
                exportOptions: { columns: ':visible:not(.notexport)' }
            }
        ],
        serverSideEnabled: false,
        pagingEnabled: true,
        persistSearchState: false,
        dataTableName: 'IssueTrackingTable',
        dynamicButtonContainerId: 'issueTrackingDynamicButtons'
    });

    if (issueTrackingTable && typeof issueTrackingTable.externalSearch === 'function') {
        issueTrackingTable.externalSearch('#issue-tracking-search', { delay: 300 });
    }

    const auditHistoryTable = initializeDataTable({
        dt: $('#AuditHistoryTable'),
        defaultVisibleColumns: ['auditTrackingNumber', 'auditDate', 'auditNote', 'actions'],
        listColumns: getAuditHistoryColumns(),
        dataEndpoint: () => unity.grantManager.applicantProfile.applicantHistory.getAuditHistoryList(getApplicantId()),
        data: () => ({}),
        responseCallback: function (r) { return { recordsTotal: r.length, recordsFiltered: r.length, data: r }; },
        actionButtons: [
            {
                text: 'ADD',
                className: 'custom-table-btn flex-none btn btn-secondary',
                action: function () { createAuditModal.open({ applicantId: getApplicantId() }); }
            },
            {
                extend: 'csv',
                text: 'Export',
                className: 'custom-table-btn flex-none btn btn-secondary',
                exportOptions: { columns: ':visible:not(.notexport)' }
            }
        ],
        serverSideEnabled: false,
        pagingEnabled: true,
        persistSearchState: false,
        dataTableName: 'AuditHistoryTable',
        dynamicButtonContainerId: 'auditHistoryDynamicButtons'
    });

    if (auditHistoryTable && typeof auditHistoryTable.externalSearch === 'function') {
        auditHistoryTable.externalSearch('#audit-history-search', { delay: 300 });
    }

    const reportsHistoryTable = initializeDataTable({
        dt: $('#ReportsHistoryTable'),
        defaultVisibleColumns: ['fiscalYear', 'reportDate', 'outstanding', 'signedOff', 'incompleteReport', 'note', 'actions'],
        listColumns: getReportsHistoryColumns(),
        dataEndpoint: () => unity.grantManager.applicantProfile.applicantHistory.getReportsHistoryList(getApplicantId()),
        data: () => ({}),
        responseCallback: function (r) { return { recordsTotal: r.length, recordsFiltered: r.length, data: r }; },
        actionButtons: [
            {
                text: 'ADD',
                className: 'custom-table-btn flex-none btn btn-secondary',
                action: function () { createReportsModal.open({ applicantId: getApplicantId() }); }
            },
            {
                extend: 'csv',
                text: 'Export',
                className: 'custom-table-btn flex-none btn btn-secondary',
                exportOptions: { columns: ':visible:not(.notexport)' }
            }
        ],
        serverSideEnabled: false,
        pagingEnabled: true,
        persistSearchState: false,
        dataTableName: 'ReportsHistoryTable',
        dynamicButtonContainerId: 'reportsHistoryDynamicButtons'
    });

    if (reportsHistoryTable && typeof reportsHistoryTable.externalSearch === 'function') {
        reportsHistoryTable.externalSearch('#reports-history-search', { delay: 300 });
    }

    // ── Modal result callbacks ─────────────────────────────────────────────────

    createFundingModal.onResult(function () {
        fundingHistoryTable.ajax.reload();
        abp.notify.success('Funding history record added.');
    });

    editFundingModal.onResult(function () {
        fundingHistoryTable.ajax.reload();
        abp.notify.success('Funding history record updated.');
    });

    createIssueModal.onResult(function () {
        issueTrackingTable.ajax.reload();
        abp.notify.success('Issue tracking record added.');
    });

    editIssueModal.onResult(function () {
        issueTrackingTable.ajax.reload();
        abp.notify.success('Issue tracking record updated.');
    });

    createAuditModal.onResult(function () {
        auditHistoryTable.ajax.reload();
        abp.notify.success('Audit history record added.');
    });

    editAuditModal.onResult(function () {
        auditHistoryTable.ajax.reload();
        abp.notify.success('Audit history record updated.');
    });

    createReportsModal.onResult(function () {
        reportsHistoryTable.ajax.reload();
        abp.notify.success('Reports history record added.');
    });

    editReportsModal.onResult(function () {
        reportsHistoryTable.ajax.reload();
        abp.notify.success('Reports history record updated.');
    });

    // ── Edit / Delete — delegated handlers on table containers ────────────────

    $('#FundingHistoryTable').on('click', 'td button.funding-edit-btn', function (event) {
        event.stopPropagation();
        let rowData = fundingHistoryTable.row(event.target.closest('tr')).data();
        editFundingModal.open({ id: rowData.id });
    });

    $('#FundingHistoryTable').on('click', '.funding-delete-btn', function (e) {
        e.preventDefault();
        let id = $(this).data('id');
        abp.message.confirm(
            'Are you sure you want to delete this funding history record?',
            'Delete Funding History',
            function (isConfirmed) {
                if (isConfirmed) {
                    unity.grantManager.applicantProfile.applicantHistory.deleteFundingHistory(id)
                        .then(function () {
                            abp.notify.success('Record deleted.');
                            fundingHistoryTable.ajax.reload();
                        })
                        .catch(function () {
                            abp.notify.error('Failed to delete record.');
                            fundingHistoryTable.ajax.reload();
                        });
                }
            }
        );
    });

    $('#IssueTrackingTable').on('click', 'td button.issue-edit-btn', function (event) {
        event.stopPropagation();
        let rowData = issueTrackingTable.row(event.target.closest('tr')).data();
        editIssueModal.open({ id: rowData.id });
    });

    $('#IssueTrackingTable').on('click', '.issue-delete-btn', function (e) {
        e.preventDefault();
        let id = $(this).data('id');
        abp.message.confirm(
            'Are you sure you want to delete this issue tracking record?',
            'Delete Issue Tracking',
            function (isConfirmed) {
                if (isConfirmed) {
                    unity.grantManager.applicantProfile.applicantHistory.deleteIssueTracking(id)
                        .then(function () {
                            abp.notify.success('Record deleted.');
                            issueTrackingTable.ajax.reload();
                        })
                        .catch(function () {
                            abp.notify.error('Failed to delete record.');
                            issueTrackingTable.ajax.reload();
                        });
                }
            }
        );
    });

    $('#AuditHistoryTable').on('click', 'td button.audit-edit-btn', function (event) {
        event.stopPropagation();
        let rowData = auditHistoryTable.row(event.target.closest('tr')).data();
        editAuditModal.open({ id: rowData.id });
    });

    $('#AuditHistoryTable').on('click', '.audit-delete-btn', function (e) {
        e.preventDefault();
        let id = $(this).data('id');
        abp.message.confirm(
            'Are you sure you want to delete this audit history record?',
            'Delete Audit History',
            function (isConfirmed) {
                if (isConfirmed) {
                    unity.grantManager.applicantProfile.applicantHistory.deleteAuditHistory(id)
                        .then(function () {
                            abp.notify.success('Record deleted.');
                            auditHistoryTable.ajax.reload();
                        })
                        .catch(function () {
                            abp.notify.error('Failed to delete record.');
                            auditHistoryTable.ajax.reload();
                        });
                }
            }
        );
    });

    $('#ReportsHistoryTable').on('click', 'td button.reports-edit-btn', function (event) {
        event.stopPropagation();
        let rowData = reportsHistoryTable.row(event.target.closest('tr')).data();
        editReportsModal.open({ id: rowData.id });
    });

    $('#ReportsHistoryTable').on('click', '.reports-delete-btn', function (e) {
        e.preventDefault();
        let id = $(this).data('id');
        abp.message.confirm(
            'Are you sure you want to delete this reports history record?',
            'Delete Reports History',
            function (isConfirmed) {
                if (isConfirmed) {
                    unity.grantManager.applicantProfile.applicantHistory.deleteReportsHistory(id)
                        .then(function () {
                            abp.notify.success('Record deleted.');
                            reportsHistoryTable.ajax.reload();
                        })
                        .catch(function () {
                            abp.notify.error('Failed to delete record.');
                            reportsHistoryTable.ajax.reload();
                        });
                }
            }
        );
    });
});
