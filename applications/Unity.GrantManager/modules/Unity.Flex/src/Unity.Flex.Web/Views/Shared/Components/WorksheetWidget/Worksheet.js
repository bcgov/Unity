$(function () {
    const editor = abp.flex.worksheetEditor;
    const l = abp.localization.getResource('Flex');
    let sectionAction = null;
    let customFieldAction = null;

    let sectionModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/UpsertSectionModal'
    });

    let customFieldModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/UpsertCustomFieldModal',
        modalClass: 'UpsertCustomFieldModal'
    });

    let editWorksheetModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/UpsertWorksheetModal'
    });

    let publishWorksheetModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/PublishWorksheetModal'
    });

    bindActionButtons();

    function bindActionButtons() {
        let addWorksheetSectionButtons = $(".add-worksheet-section-btn");

        if (addWorksheetSectionButtons) {
            addWorksheetSectionButtons.off("click.worksheet").on("click.worksheet", function (event) {
                openSectionModal(event.currentTarget.dataset.worksheetId, event.currentTarget.dataset.sectionId, event.currentTarget.dataset.action);
            });
        }

        let editWorksheetSectionButtons = $(".edit-section-btn");

        if (editWorksheetSectionButtons) {
            editWorksheetSectionButtons.off("click.worksheet").on("click.worksheet", function (event) {
                openSectionModal(event.currentTarget.dataset.worksheetId, event.currentTarget.dataset.sectionId, event.currentTarget.dataset.action);
            });
        }

        let addCustomFieldButtons = $(".add-custom-field-btn");

        if (addCustomFieldButtons) {
            addCustomFieldButtons.off("click.worksheet").on("click.worksheet", function (event) {
                openCustomFieldModal(event.currentTarget.dataset.worksheetId, event.currentTarget.dataset.sectionId, event.currentTarget.dataset.fieldId, event.currentTarget.dataset.action);
            });
        }

        let editCustomFieldButtons = $(".edit-custom-field-btn");

        if (editCustomFieldButtons) {
            editCustomFieldButtons.off("click.worksheet").on("click.worksheet", function (event) {
                openCustomFieldModal(event.currentTarget.dataset.worksheetId, event.currentTarget.dataset.sectionId, event.currentTarget.dataset.fieldId, event.currentTarget.dataset.action);
            });
        }

        let editWorksheetButtons = $(".edit-worksheet-btn");

        if (editWorksheetButtons) {
            editWorksheetButtons.off("click.worksheet").on("click.worksheet", function (event) {
                let worksheetId = event.currentTarget.dataset.worksheetId;
                openEditWorksheetModal(worksheetId);
            });
        }

        let publishWorksheetButtons = $(".publish-worksheet-btn");

        if (publishWorksheetButtons) {
            publishWorksheetButtons.off("click.worksheet").on("click.worksheet", function (event) {
                let worksheetId = event.currentTarget.dataset.worksheetId;
                openPublishWorksheetModal(worksheetId);
            });
        }

        let exportWorksheetButtons = $(".export-worksheet-btn");

        if (exportWorksheetButtons) {
            exportWorksheetButtons.off("click.worksheet").on("click.worksheet", function (event) {
                let worksheetId = event.currentTarget.dataset.worksheetId;
                let worksheetName = event.currentTarget.dataset.worksheetName;
                let worksheetTitle = event.currentTarget.dataset.worksheetTitle;
                exportWorksheet(worksheetId, worksheetName, worksheetTitle);
            });
        }

        let archiveWorksheetButtons = $(".archive-worksheet-btn");

        if (archiveWorksheetButtons) {
            archiveWorksheetButtons.off("click.worksheet").on("click.worksheet", function (event) {
                const btn = event.currentTarget;
                const worksheetId = btn.dataset.worksheetId;
                const isArchived = btn.dataset.isArchived === 'true';
                handleArchiveWorksheet(worksheetId, isArchived);
            });
        }

        let deleteWorksheetButtons = $(".delete-worksheet-btn");

        if (deleteWorksheetButtons) {
            deleteWorksheetButtons.off("click.worksheet").on("click.worksheet", function (event) {
                let btn = event.currentTarget;
                handleDeleteWorksheet(btn.dataset.worksheetId, btn.dataset.worksheetTitle, btn.dataset.worksheetName);
            });
        }

        setupTooltips();
    }

    function openEditWorksheetModal(worksheetId) {
        editor.beginEdit(worksheetId);
        editWorksheetModal.open({
            worksheetId: worksheetId,
            actionType: 'Update'
        });
    }

    editWorksheetModal.onResult(function (_, response) {
        if (response.responseText.action === 'Delete') {
            editor.forget(response.responseText.worksheetId);
            PubSub.publish('refresh_worksheet_list', { worksheetId: response.responseText.worksheetId, action: response.responseText.action });
        }
        else {
            editor.commitEdit(response.responseText.worksheetId, l('Worksheet:Editor:Action:EditWorksheet'));
            PubSub.publish('refresh_worksheet', { worksheetId: response.responseText.worksheetId, action: response.responseText.action });
        }
        abp.notify.success(
            'Operation completed successfully.',
            response.responseText.action + ' Worksheet'
        );
    });

    function openSectionModal(worksheetId, sectionId, action) {
        sectionAction = action;
        editor.beginEdit(worksheetId);
        sectionModal.open({
            worksheetId: worksheetId,
            sectionId: sectionId,
            actionType: action
        });
    }

    sectionModal.onResult(function (_, response) {
        editor.commitEdit(response.responseText.worksheetId, getActionLabel('Section', sectionAction, response));
        PubSub.publish('refresh_worksheet', { worksheetId: response.responseText.worksheetId });
    });

    function openCustomFieldModal(worksheetId, sectionId, fieldId, action) {
        customFieldAction = action;
        editor.beginEdit(worksheetId);
        customFieldModal.open({
            worksheetId: worksheetId,
            sectionId: sectionId,
            fieldId: fieldId,
            actionType: action
        });
    }

    customFieldModal.onResult(function (_, response) {
        editor.commitEdit(response.responseText.worksheetId, getActionLabel('Field', customFieldAction, response));
        PubSub.publish('refresh_worksheet', { worksheetId: response.responseText.worksheetId });
    });

    function getActionLabel(itemType, openedAction, response) {
        if (response.responseText.action === 'Delete') {
            return l(`Worksheet:Editor:Action:Delete${itemType}`);
        }
        return l(`Worksheet:Editor:Action:${openedAction === 'Insert' ? 'Add' : 'Edit'}${itemType}`);
    }

    function openPublishWorksheetModal(worksheetId) {
        publishWorksheetModal.open({
            worksheetId: worksheetId
        });
    }

    publishWorksheetModal.onResult(function (_, response) {
        editor.forget(response.responseText.worksheetId);
        PubSub.publish('refresh_worksheet', { worksheetId: response.responseText.worksheetId });
    });

    PubSub.subscribe(
        'worksheet_refreshed',
        (_, data) => {
            bindActionButtons();
            updateWorksheetAccordionButton(data);
        }
    );

    PubSub.subscribe(
        'refresh_worksheet',
        (_, data) => {
            refreshWorksheetInfoWidget(data.worksheetId);
        }
    );

    PubSub.subscribe(
        'worksheet_list_refreshed',
        () => {
            console.log('ws item');
            bindActionButtons();
        }
    );
});

function setupTooltips() {
    $('[data-toggle="tooltip"]').tooltip({
        placement: 'top',
        delay: { show: 100, hide: 0 }
    });
}

function exportWorksheet(worksheetId, worksheetName, worksheetTitle) {
    fetch(`/api/app/worksheet/export/${worksheetId}`)
        .then(response => {
            if (!response.ok) {
                throw new Error('Network response was not ok');
            }
            return response.blob();
        })
        .then(blob => {
            let url = globalThis.URL.createObjectURL(blob);
            let a = document.createElement('a');
            a.style.display = 'none';
            a.href = url;
            a.download = `worksheet_${worksheetTitle}_${worksheetName}.json`;
            document.body.appendChild(a);
            a.click();
            globalThis.URL.revokeObjectURL(url);
        })
        .catch(error => {
            console.error('There was a problem with the fetch operation:', error);
        });
}

function refreshWorksheetInfoWidget(worksheetId) {
    const url = `../Flex/Widgets/Worksheet/Refresh?worksheetId=${worksheetId}`;
    fetch(url)
        .then(response => response.text())
        .then(data => {
            document.getElementById('worksheet-info-widget-' + worksheetId).innerHTML = data;
            PubSub.publish('worksheet_refreshed', worksheetId);
        })
        .catch(error => {
            console.error('Error refreshing worksheet-info-widget:', error);
        });
}

function updateWorksheetAccordionButton(worksheetId) {
    // Get basic refreshed header level details of the worksheet
    unity.flex.worksheets.worksheetList.get(worksheetId)
        .done(function (result) {
            let titleField = $("#worksheet-title-" + worksheetId);
            let nameField = $("#worksheet-name-" + worksheetId);
            let sectionCountField = $("#worksheet-total-sections-" + worksheetId);
            let fieldsCountField = $("#worksheet-total-fields-" + worksheetId);
            let worksheetPublished = $("#worksheet-published-" + worksheetId);

            titleField?.text(result.title);
            sectionCountField?.text(result.totalSections);
            fieldsCountField?.text(result.totalFields);
            nameField?.text(result.name);
            if (result.published) {
                worksheetPublished?.removeClass('hidden');
            }
        });
}

function handleArchiveWorksheet(worksheetId, currentlyArchived) {
    const action = currentlyArchived ? 'unarchive' : 'archive';
    const label  = currentlyArchived ? 'Unarchive Worksheet' : 'Archive Worksheet';
    const message = currentlyArchived
        ? 'This worksheet will be restored and visible in the default list.'
        : 'Archived worksheets are hidden from the default view. You can find them using the Archived filter.';

    Swal.fire({
        title: label + '?',
        text: message,
        showCancelButton: true,
        confirmButtonText: 'Confirm',
        customClass: {
            confirmButton: 'btn btn-primary',
            cancelButton: 'btn btn-secondary'
        }
    }).then((result) => {
        if (result.isConfirmed) {
            unity.flex.worksheets.worksheet.archive(worksheetId, !currentlyArchived)
                .done(function () {
                    abp.flex.worksheetEditor.forget(worksheetId);
                    PubSub.publish('refresh_worksheet_list');
                    abp.notify.success(
                        currentlyArchived ? 'Worksheet has been unarchived.' : 'Worksheet has been archived.',
                        label
                    );
                })
                .fail(function () {
                    abp.notify.error('Failed to ' + action + ' the worksheet.');
                });
        }
    });
}

function handleDeleteWorksheet(worksheetId, worksheetTitle, worksheetName) {
    unity.grantManager.settingManagement.worksheetConfiguration.getDeletionCheck(worksheetId)
        .done(function (result) {
            if (result.blockingFormNames && result.blockingFormNames.length > 0) {
                abp.message.error(
                    'This worksheet cannot be deleted because it is already used by the following forms:\n' + result.blockingFormNames.join('\n'),
                    'Delete Worksheet'
                );
            } else if (result.linkedFormNames && result.linkedFormNames.length > 0) {
                abp.message.error(
                    'Unlink the worksheet (' + worksheetTitle + ' \u2013 ' + worksheetName + ') from the following forms before deletion:\n' + result.linkedFormNames.join('\n'),
                    'Delete Worksheet'
                );
            } else {
                abp.message.confirm(
                    'Are you sure you want to delete the worksheet "' + worksheetTitle + '"?',
                    'Delete Worksheet',
                    function (confirmed) {
                        if (confirmed) {
                            executeWorksheetDelete(worksheetId);
                        }
                    }
                );
            }
        })
        .fail(function (e) {
            abp.notify.error('Failed to check worksheet deletion status.');
            console.warn('Worksheet deletion check failed:', e);
        });
}

function executeWorksheetDelete(worksheetId) {
    unity.flex.worksheets.worksheet.delete(worksheetId)
        .done(function () {
            abp.flex.worksheetEditor.forget(worksheetId);
            PubSub.publish('refresh_worksheet_list', { worksheetId: worksheetId, action: 'Delete' });
            abp.notify.success('Worksheet deleted successfully.', 'Delete Worksheet');
        })
        .fail(function (e) {
            abp.notify.error('Failed to delete worksheet.');
            console.warn('Worksheet deletion failed:', e);
        });
}
