$(function () {
    const l = abp.localization.getResource('GrantManager');
    let createModal = new abp.ModalManager(abp.appPath + 'ApplicationForms/CreateModal');
    let updateModal = new abp.ModalManager(abp.appPath + 'ApplicationForms/UpdateModal');
    let tokenModal = new abp.ModalManager({
        viewUrl: '/ApplicationForms/TokenModal',
        modalClass: 'ManageTokens'
    })

    /**
     * Application Forms: List All
     */
    let dt = $('#ApplicationFormsTable');
    const listColumns = [
        {
            title: l('Actions'),
            orderable: false,
            className: 'notexport text-center',
            data: 'id',
            name: 'rowActions',
            index: 0,
            rowAction: {
                items:
                    [
                        {
                            text: l('Common:Command:Edit'),
                            action: function (data) {
                                updateModal.open({ id: data.record.id })
                            }
                        },
                        {
                            text: "Configuration",
                            action: function (data) {
                                location.href = '/ApplicationForms/Mapping?ApplicationId=' + data.record.id
                            }
                        },
                        {
                            text: l('ApplicationForms:DeleteForm'),
                            visible: abp.auth.isGranted('GrantManagerManagement.ApplicationForms.Delete'),
                            action: async function (data) {
                                const confirmed = await abp.message.confirm(
                                    l('ApplicationForms:DeleteConfirmation', data.record.applicationFormName),
                                    l('ApplicationForms:DeleteForm')
                                );
                                if (!confirmed) {
                                    return;
                                }

                                await unity.grantManager.applicationForms.applicationForm.delete(data.record.id);
                                abp.notify.success(l('ApplicationForms:DeletedSuccessfully'));
                                dataTable.ajax.reload(null, false);
                            }
                        }
                    ]
            }
        },
        {
            title: l('Common:Name'),
            data: 'applicationFormName',
            name: 'applicationFormName',
            index: 1
        },
        {
            title: l('Common:Description'),
            data: 'applicationFormDescription',
            name: 'applicationFormDescription',
            index: 2
        },
        {
            title: l('ApplicationForms:Category'),
            data: 'category',
            name: 'category',
            index: 3
        },
        {
            title: l('ApplicationForms:ChefsFormId'),
            data: 'chefsApplicationFormGuid',
            name: 'chefsApplicationFormGuid',
            index: 4
        }
    ];

    const defaultVisibleColumns = [
        'rowActions',
        'applicationFormName',
        'applicationFormDescription',
        'category',
        'chefsApplicationFormGuid'
    ];

    let responseCallback = function (result) {
        return {
            recordsTotal: result.totalCount,
            recordsFiltered: result.items.length,
            data: result.items
        };
    };

    $.fn.dataTable.Buttons.defaults.dom.button.className = 'btn flex-none';
    let actionButtons = [
        {
            text: '<i class="fa-solid fa-circle-plus align-middle"></i> <span>' + l('Common:Command:Create') + '</span>',
            titleAttr: l('Common:Command:Create'),
            id: 'CreateApplicationFormButton',
            className: 'btn-light rounded-1',
            action: (e, dt, node, config) => createApplicationFormBtn(e)
        },
        {
            extend: 'collection',
            text: '<i class="fa-solid fa-gear align-middle"></i> <span>' + l('ApplicationForms:APIConfiguration') + '</span>',
            titleAttr: l('ApplicationForms:APIConfiguration'),
            id: 'FormsManageDropdown',
            className: 'btn-light rounded-1',
            buttons: [
                {
                    text: l('ApplicationForms:UpdateAPIToken'),
                    id: 'SetApiTokenBtn',
                    action: (e, dt, node, config) => setApiTokenBtn(e)
                },
                {
                    text: l('ApplicationForms:DownloadAPIConfiguration'),
                    id: 'GetApiTokenBtn',
                    action: (e, dt, node, config) => getApiTokenBtn(e)
                }
            ]
        },
        ...commonTableActionButtons(l('ApplicationForms'))
    ];

    let dataTable = initializeDataTable({
        dt,
        defaultVisibleColumns,
        listColumns,
        maxRowsPerPage: 25,
        defaultSortColumn: 1,
        dataEndpoint: unity.grantManager.applicationForms.applicationForm.getList,
        data: {},
        responseCallback,
        actionButtons,
        serverSideEnabled: false,
        pagingEnabled: true,
        reorderEnabled: false,
        languageSetValues: {},
        dataTableName: 'ApplicationFormsTable',
        dynamicButtonContainerId: 'dynamicButtonContainerId',
        useNullPlaceholder: true,
        externalSearchId: 'search-forms',
        fixedHeaders: true,
        enableContextMenu: true,
        contextMenuActionsSelector: '[data-selector="forms-table-actions"]'
    });

    createModal.onResult(function () {
        dataTable.ajax.reload();
    });

    /**
     * Before a form is created, check whether its CHEFS Form ID is already linked:
     * a visible form blocks creation; a deleted form is offered for restore instead.
     */
    createModal.onOpen(function () {
        const $form = createModal.getForm();
        let registrationChecked = false;
        let checking = false;

        $form.abpAjaxForm({
            beforeSubmit: function () {
                if (registrationChecked) {
                    registrationChecked = false;
                    return true;
                }
                if (!checking && $form.valid()) {
                    checking = true;
                    checkChefsFormRegistration($form)
                        .then(function (canCreate) {
                            if (canCreate) {
                                registrationChecked = true;
                                $form.submit();
                            }
                        })
                        .catch(function () {
                            // abp.ajax has already shown the error to the user.
                        })
                        .finally(function () {
                            checking = false;
                        });
                }
                return false;
            }
        });
    });

    async function checkChefsFormRegistration($form) {
        const chefsFormId = ($form.find('[name$="ChefsApplicationFormGuid"]').val() || '').trim();
        const registration = await unity.grantManager.applicationForms.applicationForm
            .getChefsFormRegistration(chefsFormId);

        if (!registration?.applicationFormId) {
            return true;
        }

        if (!registration.isDeleted) {
            abp.message.warn(l('ApplicationForms:ChefsFormIdAlreadyExists', registration.applicationFormName));
            return false;
        }

        const confirmed = await abp.message.confirm(
            l('ApplicationForms:RestoreConfirmation', chefsFormId, registration.applicationFormName),
            l('ApplicationForms:RestoreForm')
        );
        if (confirmed) {
            await unity.grantManager.applicationForms.applicationForm.restore(registration.applicationFormId);
            createModal.close();
            abp.notify.success(l('ApplicationForms:RestoredSuccessfully'));
            dataTable.ajax.reload();
        }
        return false;
    }

    updateModal.onResult(function () {
        dataTable.ajax.reload();
    });

    function createApplicationFormBtn(e) {
        e.preventDefault();
        createModal.open();
    };

    function setApiTokenBtn(e) {
        e.preventDefault();
        tokenModal.open();
    };

    function getApiTokenBtn(e) {
        e.preventDefault();
        let link = document.createElement("a");
        link.setAttribute('download', '');
        link.href = '/api/app/configurationFile/applicationforms';
        document.body.appendChild(link);
        link.click();
        link.remove();
    };
});


