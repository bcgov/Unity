(function ($) {
    if (!$) {
        return;
    }

    /**
     * Unflatten dot separated JSON objects into nested objects
            return str
                .replace(/^[A-Z]/, match => match.toLowerCase())
                .replace(/\.[A-Z]/g, match => match.toLowerCase());
    /**
     * @public
     * Handles zone fieldset serialization with DTO nesting
     * @param {any} includeDisabled
     * @param {any} camelCase
     * @returns
     */
    $.fn.serializeZoneFieldsets = function (camelCase = true, includeDisabledFields = false, nested = false) {
        let $form = $(this);
        // OPTIONS NOTE: Zones to exclude
        // OPTIONS NOTE: Zones to include
        // OPTIONS NOTE: Properties to include

        // Initialize result object
        const resultObject = {};
        // Collection phase: Gather all field data in a single pass
        const data = [];

        // 1. Get standard form fields
        Array.prototype.push.apply(data, $form.serializeArray());

        // 2. Add unchecked checkboxes (serializeArray ignores them)
        $form.find("input[type=checkbox]").each(function () {
            if (!$(this).is(':checked')) {
                data.push({ name: this.name, value: this.checked });
            }
        });

        // 3. Add disabled fields (also ignored by serializeArray)
        if (includeDisabledFields) {
            $form.find(':disabled[name]').each(function () {
                const value = $(this).is(":checkbox") ?
                    $(this).is(':checked') :
                    $(this).val();

                data.push({ name: this.name, value: value });
            });
        } else {
            // Add only disabled fields marked with data-zone-include="true"
            $form.find(':disabled[name][data-zone-include="true"]').each(function () {
                const value = $(this).is(":checkbox") ?
                    $(this).is(':checked') :
                    $(this).val();

                data.push({ name: this.name, value: value });
            });
        }

        // Convert field names to camelCase if required
        if (camelCase) {
            data.forEach(item => item.name = toCamelCaseInternal(item.name));
        }

        if (nested) {
            // Transformation phase: Convert flat data to nested object structure
            data.forEach(field => {
                const nameParts = field.name.split('.');
                let current = resultObject;

                // Navigate through the object hierarchy
                for (let i = 0; i < nameParts.length - 1; i++) {
                    const part = nameParts[i];
                    if (!current[part]) {
                        current[part] = {};
                    }
                    current = current[part];
                }

                // Set the final property value
                const lastPart = nameParts[nameParts.length - 1];
                if (!current[lastPart] || Object.keys(current[lastPart]).length === 0) {
                    current[lastPart] = field.value;
                }
            });

            return resultObject;
        } else {
            return data;
        }
    };

    /**
     * Converts a string to camelCase
     * @param {string} str
     * @returns
     */
    let toCamelCaseInternal = function (str) {
        return str
            .replace(/^[A-Z]/, match => match.toLowerCase())
            .replace(/\.[A-Z]/g, match => match.toLowerCase());
    }

    /**
     * @public
     * Report fields and feildsets for the initialized component
     */
    $.fn.reportZones = function () {
        let $form = $(this);
        let tableData = [];

        $form.find('fieldset').each(function () {
            const fieldName = $(this).attr('name');

            $(this).find(':input').each(function () {
                tableData.push({
                    'fieldsetName': fieldName,
                    'id': this.id,
                    'name': this.name || '(no name)',
                    'type': this.type,
                    'tag': this.tagName.toLowerCase(),
                    'value': this.value || '(no value)'
                });
            });
        });

        console.table(tableData);
    }
})(jQuery);

class UnityChangeTrackingForm {
    constructor($form, options = {}) {

        this.options = {
            modifiedClass: options.modifiedClass || 'unity-modified-field-marker',
            saveButtonSelector: options.saveButtonSelector || '#saveButton',
            // Optional FormTracker registration key and localized label; tracking is skipped when no key is set.
            trackerKey: options.trackerKey || null,
            trackerLabel: options.trackerLabel || '',
            ...options
        };


        // Expect options.form to be a jQuery object representing the form element
        if (!$form || !($form instanceof $) || !$form.is('form')) {
            throw new Error('UnityChangeTrackingForm requires a jQuery form object in options.form');
        }

        this.form = $form;
        this.modifiedFields = new Set();
        this.originalValues = {};
        this.saveButton = $(this.options.saveButtonSelector);
        this.focusedField = null;
    }

    init() {
        this.captureInitialValues();
        this.addChangeHandler();
        this.saveButton.prop('disabled', true);
        this.registerWithFormTracker();
    }

    captureInitialValues() {
        this.form.find('input, select, textarea').each((_, element) => {
            const $el = $(element);
            const name = $el.attr('name');

            if (name) {
                // Handle different input types
                if ($el.is(':checkbox')) {
                    this.originalValues[name] = $el.prop('checked');
                } else if ($el.is(':radio')) {
                    if ($el.prop('checked')) {
                        this.originalValues[name] = $el.val();
                    }
                } else if ($el.attr('data-zone-include') === 'true') {
                    // Store whether this field should be included even when disabled
                    this.originalValues[name] = $el.val();
                } else {
                    this.originalValues[name] = $el.val();
                }
            }
        });
    }

    addChangeHandler() {
        this.form.find('input, select, textarea').on('change', (e) => {
            const $el = $(e.target);
            const name = $el.attr('name');

            if (name) {
                this.checkFieldModified($el, name);
            }
        });

        // Text fields only fire 'change' on blur, so remember the value on focus to detect pending edits.
        this.form.on('focusin', 'input, textarea', (e) => {
            this.focusedField = { element: e.target, value: e.target.value };
        });

        if (this.options.trackerKey) {
             this.form.on('input', 'input, textarea', (e) => {
                 const $element = $(e.target);
                 const name = $element.attr('name');
                 if (name) {
                     this.checkFieldModified($element, name);
                 }
             });
         }
    }

    /**
     * Whether the form has unsaved changes, including an edit in the focused text field that has not
     * fired 'change' yet (for example when the page is closed while the user is still typing).
     * @returns {boolean}
     */
    hasUnsavedChanges() {
        return this.modifiedFields.size > 0 || this.hasPendingFocusedEdit();
    }

    hasPendingFocusedEdit() {
        const element = this.focusedField?.element;
        if (!element || element !== document.activeElement || !this.form[0]?.contains(element)) {
            return false;
        }

        const name = element.name;
        if (!name || element.type === 'checkbox' || element.type === 'radio' ||
            !Object.hasOwn(this.originalValues, name)) {
            return false;
        }

        return element.value !== this.focusedField.value && element.value !== this.originalValues[name];
    }

    registerWithFormTracker() {
        if (!this.options.trackerKey || typeof FormTracker === 'undefined') {
            return;
        }

        FormTracker.register(this.options.trackerKey, {
            element: this.form,
            label: this.options.trackerLabel,
            isDirty: () => this.hasUnsavedChanges()
        });
    }

    notifyFormTracker() {
        if (this.options.trackerKey && typeof FormTracker !== 'undefined') {
            FormTracker.refresh();
        }
    }

    checkFieldModified($element, name) {
        let currentValue;

        if ($element.is(':checkbox')) {
            currentValue = $element.prop('checked');
        } else if ($element.is(':radio')) {
            if ($element.prop('checked')) {
                currentValue = $element.val();
            } else {
                return; // Skip radio buttons that aren't checked
            }
        } else if ($element.attr('data-zone-include') === 'true') {
            // Store whether this field should be included even when disabled
            currentValue = $element.val();
        } else {
            currentValue = $element.val();
        }

        const originalValue = this.originalValues[name];
    
        if (currentValue !== originalValue) {
            this.markAsModified($element, name);
        } else {
            this.markAsUnmodified($element, name);
        }

        this.updateSaveButtonState();
    }

    markAsModified($element, name) {
        this.modifiedFields.add(name);
        $element.addClass(this.options.modifiedClass);
        $element.attr('data-field-modified', 'true');
    }

    markAsUnmodified($element, name) {
        this.modifiedFields.delete(name);
        $element.removeClass(this.options.modifiedClass);
    }

    updateSaveButtonState() {
        this.saveButton.prop('disabled', this.modifiedFields.size === 0);
        this.notifyFormTracker();
    }

    setSaving(isSaving) {
        if (isSaving) {
            this.saveButton.prop('disabled', true);
        } else {
            this.updateSaveButtonState();
        }
    }

    /**
     * Reset tracking without changing values
     */
    resetTracking() {
        this.modifiedFields.clear();
        this.form.find('input, select, textarea').each((_, element) => {
            const $el = $(element);
            $el.removeClass(this.options.modifiedClass);
            $el.removeAttr('data-field-modified');
        });
        this.saveButton.prop('disabled', true);
        this.captureInitialValues();
        this.notifyFormTracker();
    }

    /**
     * Reset form to original values and clear tracking
     */
    resetForm() {
        // Reset each field to its original value
        this.form.find('input, select, textarea').each((_, element) => {
            const $el = $(element);
            const name = $el.attr('name');

            if (name && this.originalValues.hasOwnProperty(name)) {
                // Handle different input types
                if ($el.is(':checkbox')) {
                    $el.prop('checked', this.originalValues[name]);
                } else if ($el.is(':radio')) {
                    if ($el.val() === this.originalValues[name]) {
                        $el.prop('checked', true);
                    }
                } else {
                    $el.val(this.originalValues[name]);

                    // Re-apply any special formatting (like currency masks)
                    if ($el.hasClass('unity-currency-input') ||
                        $el.hasClass('numeric-mask') ||
                        $el.hasClass('percentage-mask')) {
                        $el.maskMoney('mask', this.originalValues[name]);
                    }
                }

                // Remove modification styling
                $el.removeClass(this.options.modifiedClass);
                $el.removeAttr('data-field-modified');
            }
        });

        // Clear tracking
        this.modifiedFields.clear();
        this.saveButton.prop('disabled', true);

        // Trigger change events for any dependent calculations
        this.form.find('.numeric-mask, .unity-currency-input').trigger('change');
        this.notifyFormTracker();
    }

    serializeZoneObject(camelCase = true, includeDisabledFields = false) {
        return this.form.serializeZoneFieldsets(camelCase, includeDisabledFields);
    }

    serializeZoneArray(camelCase = false, includeDisabledFields = false, nested = false) {
        return this.form.serializeZoneFieldsets(camelCase, includeDisabledFields, nested);
    }
}

class UnityZoneForm extends UnityChangeTrackingForm {
    constructor($form, options = {}) {
        super($form, options);
        this.options = {
            ...this.options,
            ...options
        };
    }

    init() {
        super.init();
        this.form.on('reset', () => this.resetTracking());
        this.initializeNumericFields();
        this.addSubmitHandler();
    }

    // NOTE Get Zone Status
    // NOTE Get field by name or id
    // NOTE Get field value by name or id

    isValid() {
        return this.form.valid();
    }

    initializeNumericFields() {
        $('.numeric-mask').maskMoney({ precision: 0 });
        $('.percentage-mask').maskMoney();

        $('.numeric-mask').each(function () {
            $(this).maskMoney('mask', this.value);
        });

        $('.percentage-mask').each(function () {
            $(this).maskMoney('mask', this.value);
        });

        $('.remove-leading-zeros').on('input', function () {
            let inputValue = $(this).val();
            let newValue = inputValue.replace(/^0+(?!$)/, '');
            $(this).val(newValue);
        });

        $('.unity-currency-input').maskMoney();
    }

    /**
    * Extracts the last two segments from a string separated by underscores,
    * and returns them joined by an underscore (e.g., "Unity_GrantManager_ApplicationManagement_Applicant_Summary" => "Applicant_Summary").
    * If the input does not have at least two segments, returns the original string.
    * @private
    * @param {string} input
    * @returns {string}
    */
    #extractZoneSuffix(input) {
        if (typeof input !== 'string') return input;
        const parts = input.split('_');
        if (parts.length < 2) return input;
        return parts.slice(-2).join('_');
    }

    addSubmitHandler() {
        this.form.on('submit', (e) => {
            e.preventDefault();
            // Include submission handler callback
            this.resetTracking();
        });
    }

    reportZones(viewExpanded = false) {
        let tableData = [];

        this.form.find('fieldset').each((_, fieldset) => {
            const fieldName = $(fieldset).attr('name');

            $(fieldset).find(':input').each((_, input) => {
                const $el = $(input);
                const name = input.name || '(no name)';

                // Get current value based on input type
                let currentValue;
                if ($el.is(':checkbox')) {
                    currentValue = $el.prop('checked');
                } else if ($el.is(':radio')) {
                    if ($el.prop('checked')) {
                        currentValue = $el.val();
                    } else {
                        currentValue = '(unchecked radio)';
                    }
                } else {
                    currentValue = $el.val() || '(no value)';
                }

                // Get original value if it exists
                const originalValue = name !== '(no name)' && this.originalValues.hasOwnProperty(name) ?
                    this.originalValues[name] : '(not tracked)';

                const isModified = this.modifiedFields.has(name);

                let tableOutput = {
                    'fieldsetName': this.#extractZoneSuffix(fieldName),
                    'id': input.id
                }
                
                if (viewExpanded) {
                    let expandedProperties = {
                        'name': name,
                        'tag': input.tagName.toLowerCase(),
                        'type': input.type
                    };

                    tableOutput = { ...tableOutput, ...expandedProperties };
                }
                
                let changeProperties = {
                    'originalValue': originalValue,
                    'currentValue': currentValue,
                    'modified': isModified
                };
                tableOutput = { ...tableOutput, ...changeProperties }; 

                tableData.push(tableOutput);
            });
        });

        console.table(tableData);
    }
}