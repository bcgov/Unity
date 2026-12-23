$(function () {
    let addWorksheetModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/UpsertWorksheetModal'
    });

    let cloneWorksheetModal = new abp.ModalManager({
        viewUrl: 'WorksheetConfiguration/CloneWorksheetModal'
    });

    bindActionButtons();
    makeSectionsAndFieldsSortable();

    function bindActionButtons() {
        let addWorksheetButton = $(".worksheet-add-btn");

        if (addWorksheetButton) {
            addWorksheetButton.off("click.worksheetList").on("click.worksheetList", function (_) {
                openAddWorksheetModal(null);
            });
        }

        let cloneWorksheetButtons = $(".clone-worksheet-btn");

        if (cloneWorksheetButtons) {
            cloneWorksheetButtons.off("click.worksheetList").on("click.worksheetList", function (event) {
                openCloneWorksheetModal(event.currentTarget.dataset.worksheetId)
            });
        }

        let worksheetSections = $(".accordion-button");

        if (worksheetSections) {
            worksheetSections.off("click.worksheetList").on("click.worksheetList", function (_) {
                updatePreview();
            });
        }
    }

    function openAddWorksheetModal(worksheetId) {
        addWorksheetModal.open({
            worksheetId: worksheetId,
            actionType: 'Insert'
        });
    }

    addWorksheetModal.onResult(function (result, response) {
        PubSub.publish('refresh_worksheet_list', { worksheetId: response.responseText.worksheetId, action: response.responseText.action });
        abp.notify.success(
            'Operation completed successfully.',
            response.responseText.action + ' Worksheet'
        );
    });

    function openCloneWorksheetModal(worksheetId) {
        cloneWorksheetModal.open({
            worksheetId: worksheetId
        });
    }

    cloneWorksheetModal.onResult(function (result, response) {
        PubSub.publish('refresh_worksheet_list');
    });   

    PubSub.subscribe(
        'refresh_worksheet_list',
        () => {
            refreshWorksheetListWidget();
            makeSectionsAndFieldsSortable();
            updatePreview();
        }
    );

    PubSub.subscribe(
        'worksheet_list_refreshed',
        () => {
            console.log('ws list');
            bindActionButtons();
            makeSectionsAndFieldsSortable();
            updatePreview();
        }
    );

    PubSub.subscribe(
        'worksheet_refreshed',
        () => {
            bindActionButtons();
            makeSectionsAndFieldsSortable();
            updatePreview();
        }
    );
});

function makeSectionsAndFieldsSortable() {
    makeCustomFieldsSortable();
    makeSectionsSortable();
}

let customFieldSortables = [];
let sectionSortables = [];

function makeCustomFieldsSortable() {
    customFieldSortables.forEach(s => s.destroy());
    customFieldSortables = [];
    document.querySelectorAll('.custom-fields-wrapper').forEach(function (div) {
        const wrapper = div.closest('.sections-wrapper-outer');
        const isEditable = wrapper?.dataset.isEditable === 'true';
        const worksheetId = wrapper?.dataset.worksheetId;
        customFieldSortables.push(new Sortable(div, {
            group: `custom-fields-${worksheetId}`,
            animation: 150,
            disabled: !isEditable,
            onEnd: function (evt) {
                updateCustomFieldsSequence(evt);
            },
            ghostClass: 'blue-background',
            onMove: function () {
                return true;
            }
        }));
    });
}

function makeSectionsSortable() {
    sectionSortables.forEach(s => s.destroy());
    sectionSortables = [];
    document.querySelectorAll('.sections-wrapper-outer').forEach(function (div) {
        const isEditable = div.dataset.isEditable === 'true';
        sectionSortables.push(new Sortable(div, {
            animation: 150,
            disabled: !isEditable,
            onEnd: function (evt) {
                updateSectionSequence(evt);
            },
            ghostClass: 'blue-background',
            onMove: function () {
                return true;
            }
        }));
    });
}

function updateCustomFieldsSequence(evt) {
    const isSameSection = evt.from === evt.to;

    if (isSameSection && evt.oldIndex === evt.newIndex) {
        return;
    }

    const fieldId = evt.item.dataset.id;
    const targetSectionId = evt.to.dataset.sectionId;

    saveMove(evt, 'Worksheet:Editor:Action:MoveField', () => isSameSection
        ? unity.flex.worksheets.worksheetSection.resequenceCustomFields(targetSectionId, evt.oldIndex, evt.newIndex, {})
        : unity.flex.worksheets.customField.moveToSection(fieldId, targetSectionId, evt.newIndex, {}),
        isSameSection ? 'Custom fields order updated.' : 'Field moved to new section.');
}

function updateSectionSequence(evt) {
    if (evt.oldIndex === evt.newIndex) {
        return;
    }

    const worksheetId = evt.target.dataset.worksheetId;

    saveMove(evt, 'Worksheet:Editor:Action:MoveSection',
        () => unity.flex.worksheets.worksheet.resequenceSections(worksheetId, evt.oldIndex, evt.newIndex, {}),
        'Sections fields order updated.');
}

function saveMove(evt, labelKey, move, successMessage) {
    const worksheetId = evt.from.closest('.sections-wrapper-outer').dataset.worksheetId;
    const itemLabel = evt.item.dataset.label ?? evt.item.querySelector('.section-item')?.dataset.label ?? '';
    const label = abp.localization.getResource('Flex')(labelKey, itemLabel);

    abp.flex.worksheetEditor.runEdit(worksheetId, label, move)
        .then(() => {
            updatePreview();
            abp.notify.success(successMessage);
        })
        .catch(error => {
            // ABP has already shown the error. Put the rows back where the server has them.
            console.warn('Failed to save the new order:', error);
            PubSub.publish('refresh_worksheet', { worksheetId: worksheetId });
        });
}

function refreshWorksheetListWidget() {
    const url = `../Flex/Widgets/WorksheetList/Refresh`;
    fetch(url)
        .then(response => response.text())
        .then(data => {
            document.getElementById('worksheet-info-widget-list').innerHTML = data;
            setTimeout(() => {
                PubSub.publish('worksheet_list_refreshed');
            }, 100);
        })
        .catch(error => {
            console.error('Error refreshing worksheet-info-list-widget:', error);
        });
}

function updatePreview() {
    let worksheets = $('button.accordion-button[aria-expanded=true]');
    const previewPane = $('#preview');

    if (worksheets?.length > 0) {
        let worksheetId = worksheets[0].dataset.worksheetId;
        const url = `../Flex/Widgets/WorksheetInstance/Refresh?`
            + `instanceCorrelationId=00000000-0000-0000-0000-000000000000&`
            + `instanceCorrelationProvider=Preview&`
            + `sheetCorrelationId=00000000-0000-0000-0000-000000000000&`
            + `sheetCorrelationProvider=Preview&`
            + `uiAnchor=Preview&`
            + `worksheetId=${worksheetId}`;
        fetch(url)
            .then(response => response.text())
            .then(data => {
                previewPane.html(data);
                $('#preview :input').prop('readonly', true);
                PubSub.publish('worksheet_preview_datagrid_refresh');
            })
            .catch(error => {
                console.error('Error generating preview:', error);
            });
    } else {
        previewPane?.html('<p>No sections to display.</p>');
    }

    $('.preview-scrollable').first().scrollTop(0);
}
