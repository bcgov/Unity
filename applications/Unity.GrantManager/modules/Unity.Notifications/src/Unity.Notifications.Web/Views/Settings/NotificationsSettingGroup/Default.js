function initializeTooltips() {
    if (typeof bootstrap === 'undefined') return;

    document.querySelectorAll('#nav-template [data-bs-toggle="tooltip"]').forEach((tooltipElement) => {
        bootstrap.Tooltip.getOrCreateInstance(tooltipElement, {
            customClass: 'notification-tooltip-popover'
        });
    });
}

$(function () {
    const UiElements = {
        saveButton: $("#saveTemplateBtn"),
        discardButton: $("#discardTemaplateBtn"),
        deleteButton: $("#deleteTeamplateBtn"),
        closeButton: $("#closeTemplateBtn"),
        addTemplateButton: $("#CreateNewTemplate"),
        templatesTable: $('#TemplatesTable')
    }

    const NotificationUiElements = {
        settingForm: $("#NotificationsSettingsForm"),
        saveButton: $("#NotificationsSaveButton"),
        discardButton: $("#NotificationsDiscardButton")
    }

    let initialFormState = NotificationUiElements.settingForm.serialize();
    let dropdownItems = [];
    let emailAttachmentsTable = null;
    let templatesDataTable = null;
    // Read the limit from the input's maxlength (rendered from EmailTemplateConsts.MaxNameLength) so it is defined in one place
    const TEMPLATE_NAME_MAX_LENGTH = Number.parseInt($('#templateName').attr('maxlength'), 10) || 50;
    let originalFormValues = {};
    let attachmentChangesPending = false;
    let defaultSendFromAddress = '';
    let templateVariableRequestVersion = 0;
    let editorInitializationPromise = Promise.resolve();

    // Attach the shared character counter (CharacterCounter.js) to inputs with data-char-count in the templates tab.
    // The script is loaded by the Configuration Management page
    function initializeTemplateNameCounter() {
        if (window.UnityCharacterCounter) {
            UnityCharacterCounter.init('#nav-template');
        }
    }

    // Using this instead of $('#templateName').val() so the counter stays in sync: the counter only listens for 'input',
    // which is not raised when a value is set from code. The triggered event also clears any template name error.
    function setTemplateName(value) {
        $('#templateName').val(value).trigger('input');
    }

    function init() {
        $('#email-attachments-section').hide();
        initializeEmailAddressDataTable();
        // The templates tab is only rendered when the user has the Notifications.Email.Template permission
        if (UiElements.templatesTable.length) {
            initializeSenderAddressSelector();
            loadActiveEmailAddresses();
            initializeTooltips();
            initializeTemplateNameCounter();
            initializeTemplateDataTables();
            initializeDivider();
            initializeRecipientSelect();
        }
        initializeTabPersistence();
        checkFormChanges();
    }

    function loadActiveEmailAddresses() {
        unity.notifications.emailAddresses.emailAddressConfigurations.getList().then(function (addresses) {
            const $sendFrom = $('#sendFrom');
            const currentAddress = $sendFrom.val() || '';
            const activeEmailAddresses = addresses.filter(address => address.isActive);
            $sendFrom.empty().append('<option value=""></option>');
            activeEmailAddresses.forEach(address => {
                $('<option>').val(address.emailAddress).text(address.emailAddress).appendTo($sendFrom);
            });
            defaultSendFromAddress = activeEmailAddresses.find(address => address.isDefault)?.emailAddress || '';
            setSendFromValue(currentAddress || defaultSendFromAddress || activeEmailAddresses[0]?.emailAddress || '');
        });
    }

    function initializeSenderAddressSelector() {
        const $sendFrom = $('#sendFrom');
        if ($sendFrom.length && $.fn?.select2) {
            $sendFrom.select2({
                theme: 'bootstrap-5',
                width: '100%',
                tags: true,
                allowClear: true,
                placeholder: 'Select or enter a from address'
            });
        }
    }

    function setSendFromValue(value) {
        const $sendFrom = $('#sendFrom');
        const selectedAddress = value || defaultSendFromAddress || '';
        const hasSelectedAddress = $sendFrom.find('option').toArray().some(function (option) {
            return option.value === selectedAddress;
        });
        if (selectedAddress && !hasSelectedAddress) {
            $('<option>').val(selectedAddress).text(selectedAddress).appendTo($sendFrom);
        }
        $sendFrom.val(selectedAddress).trigger('change');
    }

    function initializeEmailAddressDataTable() {
        const $table = $('#EmailAddressesTable');
        if (!$table.length || !$.fn.DataTable) return;

        $table.DataTable(abp.libs.datatables.normalizeConfiguration({
            processing: true,
            serverSide: false,
            paging: true,
            searching: true,
            ordering: true,
            ajax: function (requestData, callback) {
                unity.notifications.emailAddresses.emailAddressConfigurations.getList().then(function (result) {
                    callback({ recordsTotal: result.length, recordsFiltered: result.length, data: result });
                });
            },
            columnDefs: [
                { title: 'Email Address', data: 'emailAddress' },
                { title: 'Email Type', data: 'emailType', render: formatEmailType },
                { title: 'Description', data: 'description', defaultContent: '' },
                { title: 'Default', data: 'isDefault', render: data => data ? 'Yes' : 'No' },
                { title: 'Status', data: 'isActive', render: data => data ? 'Active' : 'Inactive' },
                {
                    title: 'Actions', data: null, width: '48px', className: 'text-center', orderable: false,
                    render: function (data, type, row) {
                        return `<div class="dropdown" style="float:right;">
                            <button class="btn btn-light dropbtn" type="button" aria-label="More actions" title="More actions">
                                <i class="fa-solid fa-ellipsis" aria-hidden="true"></i>
                            </button>
                            <div class="dropdown-content">
                                <button class="btn fullWidth edit-email-address" style="margin:10px" type="button" data-id="${row.id}">
                                    <i class="fa-solid fa-pencil"></i><span>Edit</span>
                                </button>
                                <button class="btn fullWidth delete-email-address" style="margin:10px" type="button" data-id="${row.id}" data-in-use="${row.isInUse}" data-is-default="${row.isDefault}">
                                    <i class="fa-regular fa-trash-can"></i><span>Delete</span>
                                </button>
                            </div>
                        </div>`;
                    }
                }
            ]
        }));

        $table.on('click', '.edit-email-address', function () {
            const row = $table.DataTable().row($(this).closest('tr')).data();
            showEmailAddressModal(row);
        });
        $table.on('click', '.delete-email-address', function () {
            const row = $table.DataTable().row($(this).closest('tr')).data();
            // A default row duplicated by another active row can be deleted; the server moves the default to the duplicate
            const hasActiveDuplicate = $table.DataTable().rows().data().toArray().some(other =>
                other.id !== row.id &&
                other.isActive &&
                other.emailAddress.toLowerCase() === row.emailAddress.toLowerCase() &&
                other.emailType.toLowerCase() === row.emailType.toLowerCase());
            if (row.isDefault && !hasActiveDuplicate) {
                abp.notify.error('The default email address cannot be deleted. Select another email address as the default first.');
                return;
            }
            if (row.isInUse) {
                abp.notify.error('This email address must first be removed from the associated configuration before it can be deleted.');
                return;
            }
            abp.message.confirm('Are you sure you want to delete this email address?', 'Delete Email Address', function (confirmed) {
                if (confirmed) unity.notifications.emailAddresses.emailAddressConfigurations.delete(row.id).then(() => $table.DataTable().ajax.reload());
            });
        });
        $('#AddEmailAddress').on('click', function () { showEmailAddressModal(null); });
    }

    function positionEmailAddressDropdown(dropdown) {
        const $dropdown = $(dropdown);
        const $content = $dropdown.find('.dropdown-content');
        if (!$content.length) return;

        const rect = dropdown.getBoundingClientRect();
        const wasVisible = $content.is(':visible');
        if (!wasVisible) $content.css({ display: 'block', visibility: 'hidden' });

        const left = Math.max(0, rect.right - $content.outerWidth());
        $content.css({ left: `${left}px`, top: `${rect.bottom}px`, right: 'auto' });

        if (!wasVisible) $content.css({ display: '', visibility: '' });
    }

    $(document).on('mouseenter.emailAddressDropdown', '#EmailAddressesTable .dropdown', function () {
        positionEmailAddressDropdown(this);
    });

    $(window).on('resize.emailAddressDropdown scroll.emailAddressDropdown', function () {
        $('#EmailAddressesTable .dropdown:has(.dropdown-content:visible)').each(function () {
            positionEmailAddressDropdown(this);
        });
    });

    function formatEmailType(data) {
        return { Sender: 'Sender Address', ReplyTo: 'Reply-to Address', NoReply: 'No-reply Address', Inbound: 'Inbound Address', Support: 'Support Address', Other: 'Other' }[data] || data;
    }

    // The "Email Address In Use" tooltip in the Edit Email Address modal is long, so it uses a manual
    // trigger and stays open while the pointer is over the button or the tooltip itself (WCAG 1.4.13).
    // The small delay lets the pointer cross the gap between the button and the tooltip.
    function initializeEmailInUseTooltip() {
        const button = document.getElementById('configuredEmailInUseTooltip');
        if (!button || typeof bootstrap === 'undefined') return;

        // Look the instance up each time, since ABP's DOM auto-init may (re)create it after this runs
        const getTooltip = () => bootstrap.Tooltip.getOrCreateInstance(button);
        const hideDelayMs = 200;
        let hideTimer = null;

        // Bootstrap's show() is not idempotent: calling it on an already-visible tooltip ends in an
        // internal _leave() that hides it. Only call show() when the tooltip is not currently visible.
        const isShown = () => {
            const tipId = button.getAttribute('aria-describedby');
            return Boolean(tipId && document.getElementById(tipId)?.classList.contains('show'));
        };
        const show = () => {
            clearTimeout(hideTimer);
            if (!isShown()) {
                getTooltip().show();
            }
        };
        const scheduleHide = () => {
            clearTimeout(hideTimer);
            hideTimer = setTimeout(() => getTooltip().hide(), hideDelayMs);
        };

        $(button)
            .on('mouseenter focus', show)
            .on('mouseleave blur', scheduleHide);
        $(document)
            .on('mouseenter', '.email-in-use-tooltip', show)
            .on('mouseleave', '.email-in-use-tooltip', scheduleHide);
        $('#emailAddressModal').on('hide.bs.modal', () => {
            clearTimeout(hideTimer);
            getTooltip().hide();
        });
    }

    initializeEmailInUseTooltip();

    function showEmailAddressModal(address) {
        const id = 'emailAddressModal';
        const item = address || { emailAddress: '', emailType: 'Sender', description: '', isActive: true, isDefault: false };
        const activeDisabled = item.isDefault ? 'disabled' : '';
        const $modal = $(`#${id}`);
        $modal.find('#emailAddressModalTitle').text(`${address ? 'Edit' : 'Add'} Email Address`);
        $modal.find('#configuredEmailInUseTooltip').toggleClass('d-none', !address);
        if (!address) {
            bootstrap.Tooltip.getInstance(document.getElementById('configuredEmailInUseTooltip'))?.hide();
        }
        $modal.find('#configuredEmailAddress').val(item.emailAddress);
        $modal.find('#configuredEmailType').val(item.emailType);
        $modal.find('#configuredEmailDescription').val(item.description);
        $modal.find('#configuredEmailDefault').prop('checked', item.isDefault);
        $modal.find('#configuredEmailActive').prop('checked', item.isActive).prop('disabled', Boolean(activeDisabled));
        const modal = bootstrap.Modal.getOrCreateInstance(document.getElementById(id));
        modal.show();
        const $emailForm = $('#configuredEmailForm');
        const emailInput = $('#configuredEmailAddress');
        const $defaultInput = $('#configuredEmailDefault');
        const $activeInput = $('#configuredEmailActive');
        $.validator.addMethod('configuredEmail', function (value, element) {
            return this.optional(element) || validateEmail(value.trim());
        }, 'Enter a valid email address.');
        $emailForm.validate({
            errorClass: 'field-validation-error',
            validClass: 'field-validation-valid',
            rules: {
                configuredEmailAddress: {
                    required: true,
                    configuredEmail: true
                }
            },
            messages: {
                configuredEmailAddress: {
                    required: 'Email Address is required.'
                }
            },
            highlight: function (element, errorClass, validClass) {
                $(element).addClass('input-validation-error').removeClass(validClass);
            },
            unhighlight: function (element, errorClass, validClass) {
                $(element).removeClass('input-validation-error').addClass(validClass);
            },
            errorPlacement: function (error, element) {
                let errorSpan = element.siblings('.field-validation-error');
                if (errorSpan.length === 0) {
                    errorSpan = $('<span class="field-validation-error"></span>').insertAfter(element);
                }
                errorSpan.text(error.text());
            }
        });
        $defaultInput.off('change.configuredEmail').on('change.configuredEmail', function () {
            if (!$(this).prop('checked') && address?.isDefault) {
                $(this).prop('checked', true);
                abp.notify.error('There must always be one default email address. Select another email address as the default to change it.');
                return;
            }
            if ($(this).prop('checked')) $activeInput.prop('checked', true);
        });
        $emailForm.off('submit.configuredEmail').on('submit.configuredEmail', function (event) {
            event.preventDefault();
            if (!$emailForm.valid()) {
                return;
            }

            const isDefault = $defaultInput.prop('checked');
            const isActive = $activeInput.prop('checked');
            if (isDefault && !isActive) {
                abp.notify.error('The default email address must be active.');
                return;
            }
            const save = function () {
                const input = { id: address?.id, emailAddress: emailInput.val().trim(), emailType: $('#configuredEmailType').val(), description: $('#configuredEmailDescription').val(), isActive, isDefault };
                const request = address ? unity.notifications.emailAddresses.emailAddressConfigurations.update(input) : unity.notifications.emailAddresses.emailAddressConfigurations.create(input);
                request.then(() => { modal.hide(); $('#EmailAddressesTable').DataTable().ajax.reload(); loadActiveEmailAddresses(); }).catch(error => abp.notify.error(error.message || 'Unable to save email address.'));
            };
            if (address && !address.isDefault && isDefault) {
                Swal.fire({
                    title: 'Change default email address?',
                    text: 'This will change the previous default email address to this email address.',
                    icon: 'warning',
                    showCancelButton: true,
                    confirmButtonText: 'OK',
                    cancelButtonText: 'Cancel'
                }).then(result => {
                    if (result.isConfirmed) save();
                });
                return;
            }
            save();
        });
    }

    function checkFormChanges() {
        let currentFormState = NotificationUiElements.settingForm.serialize();
        let isFormChanged = currentFormState !== initialFormState;

        NotificationUiElements.saveButton.prop('disabled', !isFormChanged);
        NotificationUiElements.discardButton.prop('disabled', !isFormChanged);
    }

    NotificationUiElements.settingForm.on('input change', function () {
        checkFormChanges();
    });

    NotificationUiElements.settingForm.on('submit', function (event) {
        event.preventDefault();

        if (!$(this).valid()) {
            return;
        }

        let form = $(this).serializeFormToObject();
        unity.notifications.emailNotifications.emailNotification.updateSettings(form).then(function (result) {
            $(document).trigger("AbpSettingSaved");
            initialFormState = NotificationUiElements.settingForm.serialize();
            checkFormChanges();
        }).then(function () {
            abp.notify.success('Settings saved successfully.');
        }).$catch(function (e) {
            console.warn('Failed to save settings:', e);
            abp.notify.error('Failed to save settings.');
        });

    });

    NotificationUiElements.discardButton.on('click', function () {
        NotificationUiElements.settingForm[0].reset();
        initialFormState = NotificationUiElements.settingForm.serialize();
        checkFormChanges();
    });

    init();

    // ── Tab State Persistence ─────────────────────────────────────────────
    function initializeTabPersistence() {
        const tabContainer = $('#nav-tab');

        // Save tab selection when tab changes
        tabContainer.on('shown.bs.tab', 'button[data-bs-toggle="tab"]', function () {
            localStorage.setItem('notifications-active-tab', this.id);
        });

        // Handle Templates tab visibility - redraw and reinitialize if needed
        const templateTabButton = tabContainer.find('#nav-template-tab');
        if (templateTabButton.length) {
            templateTabButton.on('show.bs.tab', function () {
                // Redraw the DataTable when tab is about to show
                if (templatesDataTable) {
                    setTimeout(() => {
                        templatesDataTable.columns.adjust().draw();
                        resizeTemplatesScrollBody();
                    }, 0);
                }
            });
        }

        // Restore saved tab on page load - but delay to ensure DOM is ready
        const savedTabId = localStorage.getItem('notifications-active-tab');
        if (savedTabId) {
            setTimeout(() => {
                const tabButton = tabContainer.find(`#${savedTabId}`);
                if (tabButton.length) {
                    const tab = new bootstrap.Tab(tabButton[0]);
                    tab.show();
                }
            }, 100);
        }
    }

    function resizeTemplatesScrollBody() {
        if (!templatesDataTable) return;
        const scrollResize = templatesDataTable.settings?.()[0]?._scrollResize;
        if (scrollResize && typeof scrollResize._size === 'function') {
            scrollResize._size();
            return;
        }

        try {
            templatesDataTable.columns.adjust();
        } catch (e) {
            console.debug('Templates table column adjust failed:', e.message);
        }
    }

    // ── Select2 Initialization ─────────────────────────────────────────────
    function initializeRecipientSelect() {
        $('#templateRecipientSelect').select2({
            theme: 'bootstrap-5',
            placeholder: 'Select recipients...',
            allowClear: false,
            width: '100%'
        });
    }

    // ── Field validation helpers ──────────────────────────────────────────
    function checkTemplateNameUnique(name, currentId, callback) {
        $.ajax({
            url: `/api/app/template/template-by-name?name=${encodeURIComponent(name)}`,
            type: 'GET',
            success: function (response) {
                const isUnique = !response?.id || response.id === currentId;
                callback(isUnique);
            },
            error: function () {
                // If check fails, allow save to proceed
                callback(true);
            }
        });
    }

    function clearFieldError(fieldId) {
        $(`#${fieldId}`).removeClass('is-invalid');
        $(`#${fieldId}-error`).text('').hide();
    }

    function markFieldError(fieldId, errorMessage) {
        $(`#${fieldId}`).addClass('is-invalid');
        $(`#${fieldId}-error`).text(errorMessage).show();
    }

    function clearAllErrors() {
        $('#templateName, #sendFrom, #subject, #templateBody, #templateRecipientCategory, #templateRecipientSelect').removeClass('is-invalid');
        $('#templateName-error, #sendFrom-error, #subject-error, #templateBody-error, #templateRecipientCategory-error, #templateRecipientSelect-error').text('').hide();
    }

    // Listen for user input to clear error styling
    $('#templateName, #sendFrom, #subject, #templateRecipientCategory').on('input change', function () {
        clearFieldError(this.id);
    });

    $('#templateBody, #templateRecipientSelect').on('input change', function () {
        clearFieldError(this.id);
    });

    // ── Recipient helpers ──────────────────────────────────────────────────
    function fetchRecipients(category) {
        return $.ajax({
            url: `/api/form-notifications/recipients?category=${encodeURIComponent(category)}`,
            type: 'GET',
            dataType: 'json'
        });
    }

    function getSelectedTemplateRecipients() {
        const val = $('#templateRecipientSelect').val();
        if (Array.isArray(val)) return val.filter(v => v && v.trim() !== '');
        return val ? [val] : [];
    }

    function setSelectedTemplateRecipients(values) {
        let valueArr;
        if (Array.isArray(values)) {
            valueArr = values;
        } else if (values) {
            valueArr = [values];
        } else {
            valueArr = [];
        }
        $('#templateRecipientSelect').val(valueArr).trigger('change');
    }

    function populateTemplateRecipients(list) {
        const sel = $('#templateRecipientSelect');
        sel.empty();
        list.forEach(r => {
            const opt = $('<option></option>').attr('value', r.id).text(r.displayName);
            sel.append(opt);
        });
    }

    // Load recipients when category changes
    $('#templateRecipientCategory').on('change', function () {
        const category = $(this).val();
        if (category) {
            fetchRecipients(category)
                .done(function (data) {
                    populateTemplateRecipients(data);
                })
                .fail(function (err) {
                    console.warn('Failed to load recipients:', err);
                });
        } else {
            $('#templateRecipientSelect').empty();
        }
    });

    // ── Open / close right panel ──────────────────────────────────────────
    function openRightPanel() {
        // Activate split layout
        $('#splitContainer').addClass('split-active');
        $('#rightPane').show();
        if (templatesDataTable) {
            templatesDataTable.columns.adjust();
        }
        if (emailAttachmentsTable) {
            emailAttachmentsTable.columns.adjust();
        }
    }

    function closeRightPanel() {
        // Deactivate split layout
        $('#splitContainer').removeClass('split-active');
        $('#rightPane').hide();
        $('#leftPane').css('flex', '');
        UiElements.deleteButton.hide();
        if (templatesDataTable) {
            templatesDataTable.columns.adjust();
        }
    }

    function populateFields(data) {
        // Store original values for discard functionality
        originalFormValues = {
            id: data.id,
            name: data.name,
            templateType: data.templateType || 'Application',
            description: data.description || '',
            sendFrom: data.sendFrom,
            subject: data.subject,
            bodyText: data.bodyText || '',
            bodyHTML: data.bodyHTML,
            recipientCategory: data.recipientCategory || '',
            recipientIdentifier: data.recipientIdentifier || ''
        };

        $('#templateId').val(data.id);
        setTemplateName(data.name);
        $('#templateType').val(data.templateType || 'Application');
        setSendFromValue(data.sendFrom);
        $('#subject').val(data.subject);
        $('#templateRecipientCategory').val(data.recipientCategory || '');

        // Load recipients if category is set
        if (data.recipientCategory) {
            fetchRecipients(data.recipientCategory)
                .done(function (list) {
                    populateTemplateRecipients(list);
                    const values = data.recipientIdentifier ? data.recipientIdentifier.split(',').map(v => v.trim()) : [];
                    setSelectedTemplateRecipients(values);
                })
                .fail(function (err) {
                    console.warn('Failed to load recipients for edit:', err);
                });
        } else {
            $('#templateRecipientSelect').empty();
            setSelectedTemplateRecipients([]);
        }

        UiElements.deleteButton.show();
        $('#email-attachments-section').show();
        attachmentChangesPending = false;
        initEmailAttachmentsTable(data.id);

        // Recalculate table columns after initialization
        if (emailAttachmentsTable) {
            setTimeout(() => {
                emailAttachmentsTable.columns.adjust().draw();
            }, 100);
        }
    }

    function populateFieldsForNewTemplate() {
        // Store original values as empty for new template
        originalFormValues = {
            id: '',
            name: '',
            templateType: 'Application',
            description: '',
            sendFrom: '',
            subject: '',
            bodyText: '',
            bodyHTML: '',
            recipientCategory: '',
            recipientIdentifier: ''
        };

        $('#templateId').val('');
        setTemplateName('');
        $('#templateType').val('Application');
        setSendFromValue('');
        $('#subject').val('');
        $('#templateRecipientCategory').val('');
        $('#templateRecipientSelect').empty().val([]).trigger('change');
        UiElements.deleteButton.hide();
        $('#email-attachments-section').hide();
        attachmentChangesPending = false;
        // Don't load attachments for new templates - they have no ID yet
    }

    UiElements.discardButton.on('click', function () {
        if (Object.keys(originalFormValues).length > 0) {
            $('#templateId').val(originalFormValues.id);
            setTemplateName(originalFormValues.name);
            $('#templateType').val(originalFormValues.templateType || 'Application');
            setSendFromValue(originalFormValues.sendFrom);
            $('#subject').val(originalFormValues.subject);
            $('#templateRecipientCategory').val(originalFormValues.recipientCategory || '');

            const editor = tinymce.get('templateBody');
            if (editor) {
                editor.setContent(originalFormValues.bodyHTML || '');
            }

            // Restore recipients
            if (originalFormValues.recipientCategory) {
                fetchRecipients(originalFormValues.recipientCategory)
                    .done(function (list) {
                        populateTemplateRecipients(list);
                        const values = originalFormValues.recipientIdentifier ? originalFormValues.recipientIdentifier.split(',').map(v => v.trim()) : [];
                        setSelectedTemplateRecipients(values);
                    })
                    .fail(function (err) {
                        console.warn('Failed to restore recipients:', err);
                    });
            } else {
                $('#templateRecipientSelect').empty().val([]).trigger('change');
            }
        }
    });

    UiElements.closeButton.on('click', function () {
        closeRightPanel();
    });

    UiElements.saveButton.on('click', function () {
        const templateId = $('#templateId').val();
        const templateName = $('#templateName').val();
        const templateType = $('#templateType').val() || 'Application';
        const sendFrom = $('#sendFrom').val();
        const subject = $('#subject').val();
        const recipientCategory = $('#templateRecipientCategory').val();
        const editor = tinymce.get('templateBody');
        const bodyHTML = editor ? editor.getContent().trim() : '';

        // Clear all previous error styles
        clearAllErrors();

        // Collect all validation errors
        const validationErrors = [];

        if (!templateName?.trim()) {
            validationErrors.push('Template name is required.');
            markFieldError('templateName', 'Template name is required.');
        } else if (templateName.length > TEMPLATE_NAME_MAX_LENGTH) {
            // Fallback for values that bypass maxlength, such as names set programmatically
            const lengthMessage = `Template name must be ${TEMPLATE_NAME_MAX_LENGTH} characters or fewer.`;
            validationErrors.push(lengthMessage);
            markFieldError('templateName', lengthMessage);
        }
        if (!sendFrom?.trim()) {
            validationErrors.push('Send From is required.');
            markFieldError('sendFrom', 'Send From is required.');
        } else if (!validateEmail(sendFrom.trim())) {
            validationErrors.push('Send From must be a valid email address.');
            markFieldError('sendFrom', 'Send From must be a valid email address.');
        }
        if (!subject?.trim()) {
            validationErrors.push('Subject is required.');
            markFieldError('subject', 'Subject is required.');
        }
        if (!bodyHTML) {
            validationErrors.push('Template body is required.');
            markFieldError('templateBody', 'Template body is required.');
        }

        // Validate recipients: if category is selected, recipients must be selected
        const selectedRecipients = getSelectedTemplateRecipients();
        if (recipientCategory && selectedRecipients.length === 0) {
            validationErrors.push('Recipients are required when Recipient Category is selected.');
            markFieldError('templateRecipientSelect', 'Recipients are required when Recipient Category is selected.');
        }

        // Show single error popup if there are validation errors
        if (validationErrors.length > 0) {
            return abp.notify.error(validationErrors.join('<br>'));
        }

        const templateData = {
            name: templateName,
            templateType: templateType,
            description: '',
            sendFrom: sendFrom,
            subject: subject,
            bodyText: '',
            bodyHTML: bodyHTML,
            recipientCategory: recipientCategory || null,
            recipientIdentifier: selectedRecipients.length > 0 ? selectedRecipients.join(',') : null
        };

        const isNewTemplate = !templateId || templateId.trim() === '';
        const templateChangesPending = hasTemplateChanges(templateData) || attachmentChangesPending;

        // Check template name uniqueness before saving
        checkTemplateNameUnique(templateName.trim(), templateId, function (isUnique) {
            if (!isUnique) {
                markFieldError('templateName', 'Template name must be unique.');
                return;
            }
            confirmTemplateAttachmentImpact(templateId, isNewTemplate, templateChangesPending)
                .then(function (confirmed) {
                    if (confirmed) {
                        performSave(isNewTemplate, templateId, templateData, templateName, sendFrom, subject, bodyHTML);
                    }
                })
                .catch(function (e) {
                    console.warn('Failed to save template:', e);
                    abp.notify.error('Failed to save template.');
                });
        });
    });

    function hasTemplateChanges(templateData) {
        const original = originalFormValues;
        const fields = ['name', 'templateType', 'description', 'sendFrom', 'subject', 'bodyText', 'bodyHTML', 'recipientCategory', 'recipientIdentifier'];

        return fields.some(field => String(templateData[field] ?? '') !== String(original[field] ?? ''));
    }

    async function confirmTemplateAttachmentImpact(templateId, isNewTemplate, templateChangesPending) {
        if (isNewTemplate || !templateChangesPending) {
            return true;
        }

        try {
            const response = await $.ajax({
                url: `/api/form-notifications/template-notification-plans/${encodeURIComponent(templateId)}`,
                type: 'GET',
                dataType: 'json'
            });
            const planNames = response.notificationPlanNames || [];
            if (planNames.length === 0) {
                return true;
            }

            const result = await Swal.fire({
                icon: 'warning',
                title: 'Template changes',
                html: '<p><strong>Warning:</strong> This template is currently associated with ' + planNames.length + ' notification plan' + (planNames.length === 1 ? '' : 's') + '. Any changes made to this template may impact these notification plan' + (planNames.length === 1 ? '' : 's') + '.</p>',
                showCancelButton: true,
                confirmButtonText: 'OK',
                cancelButtonText: 'Cancel',
                customClass: {
                    confirmButton: 'btn btn-primary',
                    cancelButton: 'btn btn-secondary'
                }
            });
            return result.isConfirmed;
        } catch (e) {
            console.warn('Failed to check template notification plans:', e);
            abp.notify.error('Unable to verify whether this template is used by a notification plan. The template was not saved.');
            return false;
        }
    }

    function performSave(isNewTemplate, templateId, templateData, templateName, sendFrom, subject, bodyHTML) {
        if (isNewTemplate) {
            // Create new template
            unity.notifications.templates.template
                .create(templateData)
                .then(function (response) {
                    abp.notify.success('Template created successfully.');
                    // Populate templateId with returned ID
                    $('#templateId').val(response.id);
                    // Update original values with new template ID and data
                    originalFormValues = {
                        id: response.id,
                        name: templateName,
                        templateType: templateData.templateType,
                        description: '',
                        sendFrom: sendFrom,
                        subject: subject,
                        bodyText: '',
                        bodyHTML: bodyHTML,
                        recipientCategory: templateData.recipientCategory || '',
                        recipientIdentifier: templateData.recipientIdentifier || ''
                    };
                    // Now show attachments section and initialize table
                    $('#email-attachments-section').show();
                    initEmailAttachmentsTable(response.id);
                    UiElements.deleteButton.show();
                    // Reload templates list
                    PubSub.publish('reload_templates_table_no_close');
                })
                .catch(function (e) {
                    console.warn('Failed to create template:', e);
                    abp.notify.error('Failed to create template.');
                });
        } else {
            // Update existing template
            unity.notifications.templates.template
                .updateTemplate(templateId, templateData)
                .then(function () {
                    attachmentChangesPending = false;
                    abp.notify.success('Template updated successfully.');
                    // Update original values after successful save
                    originalFormValues = {
                        id: templateId,
                        name: templateName,
                        templateType: templateData.templateType,
                        description: '',
                        sendFrom: sendFrom,
                        subject: subject,
                        bodyText: '',
                        bodyHTML: bodyHTML,
                        recipientCategory: templateData.recipientCategory || '',
                        recipientIdentifier: templateData.recipientIdentifier || ''
                    };
                    PubSub.publish('reload_templates_table_no_close');
                })
                .catch(function (e) {
                    console.warn('Failed to update template:', e);
                    abp.notify.error('Failed to update template.');
                });
        }
    }

    UiElements.addTemplateButton.on('click', function () {
        // Populate fields with empty values for new template
        populateFieldsForNewTemplate();
        initializeTemplateEditor({ bodyHTML: '', templateType: 'Application' });

        // Highlight nothing in the table
        $('#TemplatesTable tbody tr').removeClass('template-selected');

        // Open right panel
        openRightPanel();
    });

    function proceedWithDelete(templateId, onDelete) {
        // Destroy attachments table before deleting
        if (emailAttachmentsTable) {
            emailAttachmentsTable.destroy();
            emailAttachmentsTable = null;
        }
        unity.notifications.templates.template
            .deleteTemplate(templateId)
            .then(function () {
                abp.notify.success('Template deleted successfully.');
                onDelete();
            })
            .catch(function (e) {
                console.warn('Failed to delete template:', e);
                abp.notify.error('Failed to delete template.');
            });
    }

    function handleDeleteCanCheckSuccess(response, templateId) {
        if (response.canDelete) {
            proceedWithDelete(templateId, function () {
                PubSub.publish('reload_templates_table_with_close');
            });
        } else {
            abp.notify.error(response.errorMessage || 'This template cannot be deleted because it is currently in use.');
        }
    }

    function handleDeleteCanCheckError(templateId) {
        // If check fails, do not proceed with deletion. Let the user know the preflight check failed.
        abp.notify.error('Unable to verify whether this template can be safely deleted. Deletion has been cancelled.');
    }

    function checkCanDeleteTemplate(templateId) {
        $.ajax({
            url: `/api/form-notifications/can-delete-template/${templateId}`,
            type: 'GET',
            success: function (response) {
                handleDeleteCanCheckSuccess(response, templateId);
            },
            error: function () {
                handleDeleteCanCheckError(templateId);
            }
        });
    }

    function initiateTemplateDelete(templateId) {
        abp.message.confirm(
            'Are you sure you want to delete this template?',
            'Delete Template',
            function (confirmed) {
                if (confirmed) {
                    checkCanDeleteTemplate(templateId);
                }
            }
        );
    }

    UiElements.deleteButton.on('click', function () {
        const templateId = $('#templateId').val();
        initiateTemplateDelete(templateId);
    });

    function initializeTemplateDataTables() {
        // ── Table columns ────────────────────────────────────────────────────────
        const listColumns = [
            {
                title: 'Id',
                name: 'id',
                data: 'id',
                visible: false,
                index: 0
            },
            {
                title: 'Name',
                name: 'name',
                data: 'name',
                index: 1,
                width: '20%'
            },
            {
                title: 'Subject',
                name: 'subject',
                data: 'subject',
                index: 2,
                width: '50%'
            },
            {
                title: 'Type',
                name: 'templateType',
                data: 'templateType',
                index: 3,
                width: '10%',
                defaultContent: 'Applicant'
            },
            {
                title: 'Actions',
                name: 'actions',
                data: 'id',
                orderable: false,
                searchable: false,
                index: 4,
                width: '130px',
                render: function (data, type, row) {
                    return `
                        <div class="d-inline-flex gap-2">
                            <button class="btn btn-sm btn-action-gray template-edit-btn" data-id="${data}" title="Edit">
                                <i class="fa-solid fa-pencil"></i>
                            </button>
                            <button class="btn btn-sm btn-action-gray template-delete-btn" data-id="${data}" title="Delete">
                                <i class="fa-solid fa-xmark"></i>
                            </button>
                        </div>
                    `;
                }
            }
        ];

        const responseCallback = (result) => (
            {
                recordsTotal: result.length,
                recordsFiltered: result.length,
                data: result
            }
        );

        const actionButtons = [
            {
            }
        ];

        const defaultVisibleColumns = ['name', 'subject', 'templateType', 'actions'];
        const dt = $('#TemplatesTable');

        templatesDataTable = initializeDataTable({
            dt,
            defaultVisibleColumns,
            listColumns,
            maxRowsPerPage: 25,
            defaultSortColumn: 0,
            dataEndpoint: unity.notifications.templates.template.getTemplatesByTenant,
            data: {},
            responseCallback,
            actionButtons,
            pagingEnabled: true,
            reorderEnabled: false,
            languageSetValues: {},
            dataTableName: 'TemplatesTable',
            dynamicButtonContainerId: 'dynamicButtonContainerId',
            useNullPlaceholder: true,
            externalSearchId: 'search-prompts',
            fixedHeaders: true
        });

        // ── Helper: Select and initialize template by ID ──
        function selectTemplateById(templateId) {
            const rows = templatesDataTable.rows().data();
            for (let i = 0; i < rows.length; i++) {
                if (rows[i].id === templateId) {
                    const $row = $(templatesDataTable.row(i).node());
                    const rowData = templatesDataTable.row(i).data();
                    if (rowData) {
                        initializeTemplateEditor(rowData);
                        populateFields(rowData);

                        // Highlight selected row
                        $('#TemplatesTable tbody tr').removeClass('template-selected');
                        $row.addClass('template-selected');
                        openRightPanel();

                        // Publish event for pub/sub listeners
                        PubSub.publish('template_selected_from_email_editor', {
                            templateId: templateId
                        });
                    }
                    break;
                }
            }
        }

        // ── Auto-select template from localStorage if navigating from email editor ──
        let hasCheckedAutoSelect = false;
        $('#TemplatesTable').on('draw.dt', function () {
            if (hasCheckedAutoSelect) return; // Only check once

            const templateToSelectId = localStorage.getItem('notifications-template-to-select');
            if (!templateToSelectId) return;

            hasCheckedAutoSelect = true;
            localStorage.removeItem('notifications-template-to-select');

            // Ensure Templates tab is active
            const templateTab = document.getElementById('nav-template-tab');
            if (templateTab && !templateTab.classList.contains('active')) {
                const tab = new bootstrap.Tab(templateTab);
                tab.show();
            }

            // Wait for tab transition to complete, then find and select the template
            setTimeout(() => {
                selectTemplateById(templateToSelectId);
            }, 150);
        });

        // ── Row click → open version panel ──────────────────────────────────────
        $('#TemplatesTable').on('click', 'tbody tr', function (e) {
            // Don't intercept action-column clicks
            if ($(e.target).closest('.dropdown, .dropdown-menu, button, a').length) return;

            const rowData = templatesDataTable.row(this).data();
            if (!rowData) return;

            // Initialize the tinymce editor with the selected template data
            initializeTemplateEditor(rowData);
            populateFields(rowData);

            // Highlight selected row
            $('#TemplatesTable tbody tr').removeClass('template-selected');
            $(this).addClass('template-selected');
            openRightPanel();
        });

        // ── Edit button click ──────────────────────────────────────────────────
        $('#TemplatesTable').on('click', '.template-edit-btn', function (e) {
            e.stopPropagation();
            const rowData = templatesDataTable.row($(this).closest('tr')).data();

            if (!rowData) return;

            initializeTemplateEditor(rowData);
            populateFields(rowData);

            // Highlight selected row
            $('#TemplatesTable tbody tr').removeClass('template-selected');
            $(this).closest('tr').addClass('template-selected');
            openRightPanel();
        });

        // ── Delete button click ────────────────────────────────────────────────
        $('#TemplatesTable').on('click', '.template-delete-btn', function (e) {
            e.stopPropagation();
            const templateId = $(this).data('id');
            initiateTemplateDelete(templateId);
        });

        // Removed nested functions - now defined at global scope above
    }


    function fetchTemplateVariables(templateType) {
        return $.ajax({
            url: `/api/app/template/template-variables?templateType=${encodeURIComponent(templateType)}`,
            type: 'GET',
            dataType: 'json'
        });
    }

    function initializeTemplateEditor(data) {
        const templateType = data?.templateType || 'Application';
        const requestVersion = ++templateVariableRequestVersion;
        $('#templateType').val(templateType);
        dropdownItems = [];

        fetchTemplateVariables(templateType)
            .done(function (response) {
                const nextDropdownItems = (response || [])
                    .filter(item => item.token !== 'contact_full_name' && item.token !== 'contact2_full_name')
                    .map(function (item) {
                        return {
                            text: item.name,
                            value: item.token
                        };
                    });
                editorInitializationPromise = editorInitializationPromise.then(function () {
                    if (requestVersion !== templateVariableRequestVersion) return;
                    dropdownItems = nextDropdownItems;
                    return initializeEditor(data, dropdownItems);
                });
            })
            .fail(function () {
                if (requestVersion !== templateVariableRequestVersion) return;
                abp.notify.error('Unable to load template variables.');
                editorInitializationPromise = editorInitializationPromise.then(function () {
                    if (requestVersion !== templateVariableRequestVersion) return;
                    return initializeEditor(data, []);
                });
            });
    }

    $('#templateType').on('change', function () {
        const selectedType = $(this).val() || 'Applicant';
        const previousType = originalFormValues.templateType || 'Application';
        const editor = tinymce.get('templateBody');
        const bodyHTML = editor ? editor.getContent() : '';

        const reloadEditor = function () {
            initializeTemplateEditor({
                bodyHTML: bodyHTML,
                templateType: selectedType
            });
        };

        if (selectedType === previousType || !bodyHTML.trim()) {
            reloadEditor();
            return;
        }

        abp.message.confirm(
            'Changing the template type will change the available variables. Continue?',
            'Change Template Type',
            function (confirmed) {
                if (confirmed) {
                    reloadEditor();
                } else {
                    $('#templateType').val(previousType);
                }
            }
        );
    });

    function initEmailAttachmentsTable(templateId) {
        // Destroy existing table if it exists
        if (emailAttachmentsTable) {
            emailAttachmentsTable.destroy();
            emailAttachmentsTable = null;
        }

        // Skip initialization if no template ID provided
        if (!templateId) {
            return;
        }

        // Ensure table has 100% width
        $('#EmailAttachmentsTable').css('width', '100%');

        emailAttachmentsTable = $('#EmailAttachmentsTable').DataTable(
            abp.libs.datatables.normalizeConfiguration({
                serverSide: false,
                order: [[2, 'asc']],
                searching: false,
                paging: false,
                select: false,
                info: false,
                scrollX: true,
                scrollY: '200px',
                scrollCollapse: true,
                ajax: abp.libs.datatables.createAjax(
                    unity.notifications.emails.emailLogAttachment.getListByTemplateId,
                    function () { return templateId; },
                    function (result) { return { data: result }; }
                ),
                columnDefs: [
                    {
                        targets: 0,
                        title: 'Document Name',
                        data: 'fileName',
                        className: 'data-table-header text-break text-start',
                        width: '40%'
                    },
                    {
                        targets: 1,
                        title: 'Date',
                        data: 'time',
                        className: 'data-table-header text-start',
                        width: '130px',
                        render: function (data, type) {
                            if (type === 'display' || type === 'filter') {
                                return new Date(data).toDateString();
                            }
                            return data;
                        }
                    },
                    {
                        targets: 2,
                        title: 'Attached by',
                        data: 'attachedBy',
                        className: 'data-table-header text-start',
                        width: '25%'
                    },
                    {
                        targets: 3,
                        title: 'File Size',
                        data: 'fileSize',
                        className: 'data-table-header text-start',
                        width: '90px',
                        render: function (data) {
                            if (!data) return '—';
                            const mb = data * 0.000001;
                            return mb >= 1 ? mb.toFixed(2) + ' MB' : (data / 1024).toFixed(0) + ' KB';
                        }
                    },
                    {
                        targets: 4,
                        title: 'Actions',
                        data: 'id',
                        width: '80px',
                        className: 'text-start',
                        orderable: false,
                        render: function (data) {
                            return generateEmailAttachmentButtonContent(data);
                        }
                    }
                ],
                drawCallback: function () {
                    if (emailAttachmentsTable) {
                        emailAttachmentsTable.columns.adjust();
                    }
                }
            })
        );
    }


    $('#email_attachment_upload_btn').on('click', function () {
        $('#email_attachment_upload').click();
    });

    $('#email_attachment_upload').on('change', function () {
        uploadEmailFiles('email_attachment_upload');
    });

    function uploadEmailFiles(inputId) {
        const templateId = $('#templateId').val();
        const input = document.getElementById(inputId);
        if (!input?.files?.length) return;

        let allowedTypes;
        try {
            allowedTypes = JSON.parse(decodeURIComponent($('#AllowedFileTypes').val()));
            if (!Array.isArray(allowedTypes)) {
                throw new TypeError('AllowedFileTypes did not parse to an array');
            }
        } catch (e) {
            console.warn('Unable to parse allowed file types configuration:', e);
            abp.notify.error('Unable to determine allowed file types. Please contact support.');
            return;
        }
        const maxFileSize = decodeURIComponent($('#EmailAttachmentMaxFileSize').val());

        let isAllowedTypeError = false;
        let isMaxFileSizeError = false;
        const formData = new FormData();

        for (let file of input.files) {
            const ext = file.name.slice(file.name.lastIndexOf('.') + 1).toLowerCase();
            if (!allowedTypes.includes(ext)) {
                isAllowedTypeError = true;
            }
            if (file.size * 0.000001 > maxFileSize) {
                isMaxFileSizeError = true;
            }
            formData.append('files', file);
        }

        if (isAllowedTypeError) {
            input.value = '';
            return abp.notify.error('Error', 'File type not supported');
        }
        if (isMaxFileSizeError) {
            input.value = '';
            return abp.notify.error(
                'File Too Large',
                'The selected file exceeds the maximum allowed size of ' + maxFileSize + ' MB for email attachments. Please select a smaller file.'
            );
        }

        const totalMaxFileSize = Number.parseFloat(
            decodeURIComponent($('#TotalEmailAttachmentMaxFileSize').val()) || '25'
        );
        let existingTotalBytes = 0;
        if (emailAttachmentsTable) {
            emailAttachmentsTable.rows().data().each(function (row) {
                existingTotalBytes += (row.fileSize || 0);
            });
        }
        let newFilesBytes = 0;
        for (let file of input.files) {
            newFilesBytes += file.size;
        }
        const combinedMB = (existingTotalBytes + newFilesBytes) * 0.000001;
        if (combinedMB > totalMaxFileSize) {
            input.value = '';
            return abp.notify.error(
                'Total Size Exceeded',
                'The total size of all attachments would exceed the maximum allowed ' + totalMaxFileSize +
                ' MB. Please remove existing attachments or select a smaller file.'
            );
        }

        $.ajax({
            url: `/api/app/attachment/template/${templateId}/upload`,
            type: 'POST',
            data: formData,
            processData: false,
            contentType: false,
            xhr: function () {
                const xhr = new globalThis.XMLHttpRequest();
                xhr.upload.addEventListener('progress', function (e) {
                    if (e.lengthComputable) {
                        const pct = Math.round((e.loaded / e.total) * 100);
                        $('#attachment-upload-progress-bar')
                            .css('width', pct + '%')
                            .attr('value', pct)
                            .text(pct + '%');
                    }
                });
                return xhr;
            },
            beforeSend: function () {
                $('#email_attachment_upload_btn')
                    .html('<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span>Uploading...')
                    .prop('disabled', true);
                $('#attachment-upload-progress-bar').css('width', '0%').text('0%');
                $('#attachment-upload-progress').show();
            },
            success: function () {
                attachmentChangesPending = true;
                PubSub.publish('reload_email_attachments_table');
            },
            error: function (xhr) {
                abp.notify.error(xhr.responseText || 'Failed to upload attachment.');
            },
            complete: function () {
                input.value = '';
                $('#email_attachment_upload_btn')
                    .html('<i class="fa-solid fa-plus me-1"></i>Add Attachments')
                    .prop('disabled', false);
                $('#attachment-upload-progress').hide();
            }
        });
    }

    // ── Draggable divider ─────────────────────────────────────────────────────
    function initializeDivider() {

        const $divider = $('#divider');
        const $leftPane = $('#leftPane');
        const $rightPane = $('#rightPane');
        const $container = $('#splitContainer');

        let isDragging = false;
        let dragStartX = 0;
        let dragStartLeft = 0;

        $divider.on('mousedown', function (e) {
            isDragging = true;
            dragStartX = e.clientX;
            dragStartLeft = $leftPane.width();
            $divider.addClass('dragging');
            $('body').addClass('split-dragging');
            e.preventDefault();
        });

        $(document).on('mousemove.splitDrag', function (e) {
            if (!isDragging) return;

            const totalWidth = $container.width();
            const dividerW = $divider.outerWidth();
            const delta = e.clientX - dragStartX;
            let newLeft = dragStartLeft + delta;
            const minLeft = totalWidth * 0.2;
            const maxLeft = totalWidth * 0.8 - dividerW;

            newLeft = Math.max(minLeft, Math.min(maxLeft, newLeft));

            const leftPct = (newLeft / totalWidth * 100).toFixed(2);
            const rightPct = ((totalWidth - newLeft - dividerW) / totalWidth * 100).toFixed(2);

            $leftPane.css('flex', `0 0 ${leftPct}%`);
            $rightPane.css({ 'flex': 'none', 'width': rightPct + '%' });

            // Recalculate table columns while dragging
            if (emailAttachmentsTable) {
                emailAttachmentsTable.columns.adjust();
            }
        });

        $(document).on('mouseup.splitDrag', function () {
            if (isDragging) {
                isDragging = false;
                $divider.removeClass('dragging');
                $('body').removeClass('split-dragging');

                // Final recalculation after dragging completes
                if (emailAttachmentsTable) {
                    emailAttachmentsTable.columns.adjust().draw();
                }
            }
        });
    }

    PubSub.subscribe('reload_email_attachments_table', () => {
        reloadEmailAttachmentsTable();
    });

    PubSub.subscribe('template_attachment_changed', () => {
        attachmentChangesPending = true;
    });

    function reloadEmailAttachmentsTable() {
        if (emailAttachmentsTable) {
            emailAttachmentsTable.ajax.reload();
        }
    }

    function reloadTemplatesTable() {
        if (templatesDataTable) {
            templatesDataTable.ajax.reload();
        }
    }

    function reloadTemplatesTableAndClose() {
        if (templatesDataTable) {
            templatesDataTable.ajax.reload();
            closeRightPanel();
        }
    }

    PubSub.subscribe('reload_templates_table_no_close', () => {
        reloadTemplatesTable();
    });

    PubSub.subscribe('reload_templates_table_with_close', () => {
        reloadTemplatesTableAndClose();
    });


});

function initializeEditor(data, dropdownItems) {
    const templateId = 'templateBody';

    // Remove existing editor instance if it exists
    const existingEditor = tinymce.get(templateId);
    if (existingEditor) {
        tinymce.remove(existingEditor);
    }

    return tinymce.init({
        license_key: 'gpl',
        selector: `#${templateId}`,
        plugins: 'lists link image preview code',
        menubar: 'file edit view insert format tools',
        toolbar: 'variablesButton | undo redo | styles | bold italic | alignleft aligncenter alignright alignjustify | bullist numlist | link image | code preview',
        resize: true,
        statusbar: true,
        elementpath: false,
        branding: false,
        promotion: false,
        content_css: false,
        skin: false,
        setup: function (editor) {
            setupEditor(editor, templateId, templateId, data, dropdownItems);
        }
    });
}

function setupEditor(editor, id, editorId, data, dropdownItems) {
    editor.ui.registry.addMenuButton('variablesButton', {
        text: 'Variables',
        fetch: (callback) => {
            const items = dropdownItems.map(item => ({
                type: 'menuitem',
                text: item.text,
                onAction: () => {
                    editor.insertContent(`{{${item.value}}}`);
                }
            }));
            callback(items);
        }
    });

    editor.on('init', function () {
        editor.mode.set('design');
        if (data?.bodyHTML !== undefined) {
            editor.setContent(data.bodyHTML);
        }
    });
}

function fetchVariablesMenuItems(dropdownItems, editor) {
    return function (callback) {
        const items = createMenuItems(dropdownItems, editor);
        callback(items);
    };
}

function createMenuItems(dropdownItems, editor) {
    return dropdownItems.map(item => ({
        type: 'menuitem',
        text: item.text,
        onAction: () => {
            editor.insertContent(`{{${item.value}}}`);
        }
    }));
}

/**
 * Generates HTML for email attachment button
 * @param {string} attachmentId - Attachment ID
 * @returns {string} HTML for attachment button
 */
function generateEmailAttachmentButtonContent(attachmentId) {
    return `<button class="btn fullWidth btn  btn-action-gray" style="margin:10px" type="button" onclick="deleteEmailAttachment('${attachmentId}')">
                <i class="fa-solid fa-xmark"></i>
            </button>`;
}


/**
 * Deletes email attachment with confirmation
 * @param {string} attachmentId - Attachment ID to delete
 */
function deleteEmailAttachment(attachmentId) {
    const templateId = $('#templateId').val();
    const planImpactCheck = isConfigurationManagementTemplateEditor()
        ? checkScheduledPlanImpactForAttachmentDelete(templateId)
        : Promise.resolve(true);

    planImpactCheck.then(function (confirmed) {
        if (!confirmed) return;

        abp.message.confirm(
            'Are you sure you want to delete this attachment?',
            'Delete Attachment',
            function (deleteConfirmed) {
                if (!deleteConfirmed) return;

                unity.notifications.emails.emailLogAttachment
                    .delete(attachmentId)
                    .then(function () {
                        PubSub.publish('template_attachment_changed');
                        abp.notify.success('Attachment deleted successfully.');
                        PubSub.publish('reload_email_attachments_table');
                    })
                    .catch(function (e) {
                        console.warn('Failed to delete attachment:', e);
                        abp.notify.error('Failed to delete attachment.');
                    });
            }
        );
    }).catch(function (e) {
        console.warn('Failed to delete attachment:', e);
        abp.notify.error('Failed to delete attachment.');
    });
}

function isConfigurationManagementTemplateEditor() {
    return window.location.pathname.toLowerCase() === '/configurationmanagement' &&
        $('#nav-template').length > 0 &&
        $('#TemplatesTable').length > 0 &&
        $('#templateId').length > 0;
}

async function checkScheduledPlanImpactForAttachmentDelete(templateId) {
    if (!templateId) return true;

    try {
        const response = await $.ajax({
            url: `/api/form-notifications/template-notification-plans/${encodeURIComponent(templateId)}`,
            type: 'GET',
            dataType: 'json'
        });
        const planNames = response.notificationPlanNames || [];
        if (planNames.length === 0) return true;

        const result = await Swal.fire({
            icon: 'warning',
            title: 'Scheduled notification impact',
            html: '<p><strong>Warning:</strong> This template is currently associated with ' + planNames.length + ' notification plan' + (planNames.length === 1 ? '' : 's') + '. Any changes made to this template may impact these notification plan' + (planNames.length === 1 ? '' : 's') + '.</p>',
            showCancelButton: true,
            confirmButtonText: 'OK',
            cancelButtonText: 'Cancel',
            customClass: {
                confirmButton: 'btn btn-primary',
                cancelButton: 'btn btn-secondary'
            }
        });
        return result.isConfirmed;
    } catch (e) {
        console.warn('Failed to check template notification plans:', e);
        abp.notify.error('Unable to verify whether this template is used by a scheduled notification plan. The attachment was not deleted.');
        return false;
    }
}

/**
  * Validates email format
  * @param {string} email - Email address to validate
  * @returns {boolean} True if valid email format
  */
function validateEmail(email) {
    // Optimized regex to prevent ReDoS: use atomic-like patterns with specific character classes
    const emailRegex = /^[a-zA-Z0-9._%-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$/;
    return emailRegex.exec(String(email).toLowerCase()) !== null;
}
