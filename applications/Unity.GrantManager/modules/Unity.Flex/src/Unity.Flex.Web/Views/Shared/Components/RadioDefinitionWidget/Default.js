$(function () {
    let addRadioOption;
    let radioOptionsTable;
    let newRowControl = 'new-radio-row';
    let deleteClass = 'delete-radio-option';
    let newListItemTable = 'add-new-radio-table';
    let validityClass = 'radio-input-valid';
    let newRowIndex = 0;

    function bindRootActions() {
        addRadioOption = $('#add-radio-option-btn');

        bindNewKeyValueOption(newListItemTable, addRadioOption, 'option');
        bindSaveOption();
        bindCancelOption();
        bindNewRowKeyCheck(newRowControl);
    }

    function bindSaveOption() {
        let save = $('#save-radio-option-btn');
        if (save) {
            save.on('click', function () {
                let row = getNewInputRow(newRowControl);

                if (!validateInputCharacters(newRowControl))
                    return;

                let sanitizedLabel = sanitizeInput(row.label);
                let sanitizedValue = sanitizeInput(row.key);

                // Add valid row to table
                $('#radio-options-table').find('tbody')
                    .append(getRowTemplate(sanitizedValue, sanitizedLabel));

                cancelAddRow();

                // bind actions only for last item added
                bindNewRowActions();
                bindNewRowInputChanges();
            });
        }
    }

    function getRowTemplate(value, label) {
        newRowIndex++;
        let rowId = `new-radio-${newRowIndex}`;
        return `<tr><td class="radio-options-preview-column"><input type="radio" name="radio_input" aria-label="${label}" />
        </td><td><input type="text" class="form-control key-input" name="RadioValues" value="${value}" minlength="1" maxlength="100" required id="${rowId}-value" aria-label="Value" />
        </td><td><input type="text" class="form-control" name="RadioLabels" value="${label}" maxlength="250" required id="${rowId}-label" aria-label="Label" />
        </td><td><button id="${rowId}-delete-btn" class="delete-radio-option btn btn-danger" type="button" data-busy-text="Processing..." data-bs-toggle="tooltip" data-bs-placement="top" aria-label="Delete" data-bs-original-title="Delete">
        <i class="fa-regular fa-trash-can"></i></button></td></tr>`;
    }

    function bindCancelOption() {
        let cancel = $('#cancel-radio-option-btn');
        if (cancel) {
            cancel.on('click', function () {
                cancelAddRow();
            });
        }
    }

    function cancelAddRow() {
        let newRowTable = $('#' + newListItemTable);

        $('#new-row-key').val('');
        $('#new-row-label').val('');

        $('#new-row-label').blur();
        newRowTable.toggleClass('hidden');
        addRadioOption.toggleClass('hidden');
        clearSummaryError();
    }

    function bindNewRowActions() {
        // get last row of table
        let lastRow = radioOptionsTable.rows[radioOptionsTable.rows.length - 1];
        let deleteBtn = $(lastRow).find('.' + deleteClass);
        if (deleteBtn) {
            bindDeleteAction(deleteBtn, radioOptionsTable);
        }
    }

    function bindNewRowInputChanges() {
        // get last row of table
        let lastRow = radioOptionsTable.rows[radioOptionsTable.rows.length - 1];
        let keyInput = $(lastRow).find('.key-input');
        if (keyInput) {
            bindInputChanges(keyInput, validityClass);
        }
    }

    function init() {
        radioOptionsTable = document.getElementById('radio-options-table');
        bindRootActions();
        bindRowActions(deleteClass, radioOptionsTable);
        bindInputChanges($('.key-input'), validityClass);
    }

    PubSub.subscribe(
        'radio_definition_widget_fired',
        () => {
            init();
        }
    );
});
