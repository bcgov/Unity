(function ($) {
    $(function () {
        const l = abp.localization.getResource('GrantManager');
        const dt = $('#AccessLogsTable');

        // Only IT Operations have this section
        if (!dt.length) {
            return;
        }

        const fromDate = $('#access-logs-from-date');
        const toDate = $('#access-logs-to-date');

        function column(index, name, titleKey, options) {
            return {
                title: l(titleKey),
                name: name,
                data: name,
                className: 'data-table-header',
                index: index,
                render: $.fn.dataTable.render.text(),
                ...options
            };
        }

        const accessLogsTable = initializeDataTable({
            dt,
            listColumns: [
                column(0, 'userName', 'OffHoursReport:User'),
                column(1, 'tenantName', 'AccessLogs:Tenant', {
                    render: (data, type) => $.fn.dataTable.render.text().display(data ?? l('AccessLogs:Host'))
                }),
                column(2, 'periodStart', 'AccessLogs:Period', {
                    render: (data, type, row) => $.fn.dataTable.render.text().display(`${data} - ${row.periodEnd}`)
                }),
                column(3, 'firstSeen', 'OffHoursReport:FirstSeen'),
                column(4, 'lastSeen', 'OffHoursReport:LastSeen'),
                column(5, 'requestCount', 'OffHoursReport:Requests'),
                column(6, 'clientIpAddress', 'AccessLogs:IpAddress')
            ],
            defaultVisibleColumns: [],
            defaultSortColumn: { name: 'lastSeen', dir: 'desc' },
            dataEndpoint: unity.grantManager.accessLogs.offHoursAccessLog.getList,
            data: function () {
                return {
                    fromDate: fromDate.val() || null,
                    toDate: toDate.val() || null
                };
            },
            actionButtons: [],
            serverSideEnabled: true,
            pagingEnabled: true,
            reorderEnabled: true,
            disableFilterColumns: true,
            languageSetValues: {},
            dynamicButtonContainerId: 'access-logs-buttons',
            externalSearchId: 'search-access-logs',
            fixedHeaders: true
        });

        fromDate.add(toDate).on('change', function () {
            accessLogsTable.ajax.reload();
        });

        accessLogsTable.on('draw', function () {
            $(this).closest('.dataTables_wrapper').find('.tr-toggle-filter').hide();
        });
    });
})(jQuery);
