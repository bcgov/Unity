// Wrapped in a named, re-callable function (rather than a bare $(document).ready IIFE) so this widget can be
// mounted more than once per page — e.g. re-initialized against a freshly swapped-in DOM each time a different
// application's draft is selected in the bulk-send modal's edit panel. Every handler bound to a *persistent*
// target (document, a page-level scroll container, PubSub's own global subscriber registry) is explicitly
// unbound/unsubscribed before re-binding below, so repeated calls don't accumulate duplicate listeners. Handlers
// bound to elements that are part of this widget's own markup (e.g. #btn-save-top, the attachments table) don't
// need that treatment: each call captures fresh references to the newly-rendered DOM, and the previous DOM (with
// whatever was bound to it) is simply discarded along with the old closure.
function initializeEmailsWidget() {
    const $emailForm = $('#EmailForm').first();
    if ($emailForm.closest('#composeAndSendEmailModal').length &&
        $emailForm.find('#NoDraftPreviewMode[value="true"]').length) {
        return;
    }

    // Keep the guard outside the implementation; NUglify can otherwise move these handlers out of their variable scope.
    initializeDraftEmailsWidget();
}

function initializeDraftEmailsWidget() {
    const l = abp.localization.getResource('GrantManager');
    const BC_PERMANENT_DST_ZONE = 'UTC-7';
    const emptyGuid = '00000000-0000-0000-0000-000000000000';
    const applicantId = $('#EmailApplicantId').val() || emptyGuid;
    const isApplicantEmail = applicantId !== emptyGuid;
    const templateType = isApplicantEmail ? 'Applicant' : 'Application';
    const refreshTopic = isApplicantEmail ? 'refresh_applicant_emails' : 'refresh_application_emails';
    const selectedTopic = isApplicantEmail ? 'applicant_email_selected' : 'email_selected';
    const deletedTopic = isApplicantEmail ? 'applicant_draft_email_deleted' : 'draft_email_deleted';
    // Server-computed owner-type capabilities; the server still enforces every action.
    const $emailsContainer = $('#EmailForm').closest('.emails-container');
    const capabilities = {
        canCreate: $emailsContainer.data('can-create') === true,
        canEdit: $emailsContainer.data('can-edit') === true,
        canSend: $emailsContainer.data('can-send') === true
    };
    // Close dropdown menus when clicking outside
    $(document).off('click.emailWidgetDropdown').on('click.emailWidgetDropdown', function (e) {
        if (!$(e.target).closest('.tinymce-menu-button, .custom-dropdown-menu').length) {
            $('.custom-dropdown-menu').remove();
        }
    });

    const UIElements = {
        applicationId: $('#EmailForm #ApplicationId').val() || $('#DetailsViewApplicationId').val() || emptyGuid,
        btnSend: $('#btn-send-top'),
        btnSendDropdown: $('#btn-send-dropdown'),
        btnSave: $('#btn-save-top'),
        btnDiscard: $('#btn-send-discard-top'),
        btnSendClose: $('#btn-send-close-top'),
        btnConfirmSend: $('#btn-confirm-send'),
        btnCancelEmail: $('#btn-cancel-email'),
        btnNewEmail: $('#btn-new-email'),
        btnShowBCC: $('#btn-show-bcc'),
        btnEmailTypeMail: $('#email-type-mail'),
        btnEmailTypeTemplate: $('#email-type-template'),
        templateModalBackdrop: $('#template-modal-backdrop'),
        templateModal: $('#template-selection-modal'),
        templateSelectionDropdown: $('#TemplateSelectionDropdown'),
        btnTemplateCancel: $('#btn-template-cancel'),
        btnTemplateModalClose: $('#btn-template-modal-close'),
        emailForm: $('#EmailForm'),
        inputEmailId: $('#EmailId'),
        inputEmailTo: $($('#EmailTo')[0]),
        inputEmailToField: $('#EmailTo')[0],
        inputEmailCC: $($('#EmailCC')[0]),
        inputEmailBCC: $($('#EmailBCC')[0]),
        inputEmailFrom: $($('#EmailFrom')[0]),
        inputEmailSubject: $($('#EmailSubject')[0]),
        inputEmailBody: $($('#EmailBody')[0]),
        inputOriginalEmailTo: $($('#OriginalDraftEmailTo')[0]),
        inputOriginalEmailCC: $($('#OriginalDraftEmailCC')[0]),
        inputOriginalEmailBCC: $($('#OriginalDraftEmailBCC')[0]),
        inputOriginalEmailFrom: $($('#OriginalDraftEmailFrom')[0]),
        inputOriginalEmailSubject: $($('#OriginalDraftEmailSubject')[0]),
        inputOriginalEmailBody: $($('#OriginalDraftEmailBody')[0]),
        emailSpinner: $('#spinner-modal'),
        confirmationModal: $('#confirmation-modal'),
        alertEmailReadonly: $('#email-alert-readonly'),
        inputSendOnDateTime: $('#SendOnDateTime'),
        delayDateTimeValidation: $('#delay-datetime-validation'),
        sendOnDisplay: $('#send-on-display'),
        btnClearSchedule: $('#btn-clear-schedule'),
        scheduleModalBackdrop: $('#schedule-modal-backdrop'),
        scheduleModal: $('#schedule-send-modal'),
        scheduleModalValidation: $('#schedule-modal-validation'),
        scheduleCalendarGrid: $('#schedule-calendar-grid'),
        calendarMonthYear: $('#calendar-month-year'),
        btnCalendarPrev: $('#btn-calendar-prev'),
        btnCalendarNext: $('#btn-calendar-next'),
        scheduleDateInput: $('#schedule-date-input'),
        scheduleDateValidation: $('#schedule-date-validation'),
        scheduleTimeSelect: $('#schedule-time-select'),
        btnScheduleCancel: $('#btn-schedule-cancel'),
        btnScheduleConfirm: $('#btn-schedule-confirm'),
        btnScheduleModalClose: $('#btn-schedule-modal-close'),
        btnOpenScheduleModal: $('#btn-open-schedule-modal'),
        bccInputRow: $('#bcc-input-row')
    };

    const isNotificationEmail = $('#NotificationEmailContext').val() === 'true';
    if (isNotificationEmail) {
        $('#notificationEmailModal #btn-send-close-top').hide();
    }

    let defaultValues = {
        emailTo: '',
        emailFrom: '',
        emailCC: '',
        emailBCC: ''
    };
    let applicationDetails;
    let mappingConfig;
    let editorInstance;
    let isNewEmailDraft = false;
    let isDiscardingDraft = false;
    let draftHasUnsavedChanges = false; // Mirrors the Save button's enabled state for FormTracker
    let newDraftId = null;
    let selectedEmailData = null; // Store original email data when selected from table
    let emailAttachmentsTable = null;
    let activeTemplateId = null; // Track if a template has been applied to the current draft
    let originalTemplateState = { name: '', id: '' }; // Baseline template for discard restore
    let activeTemplateAttachmentCount = 0; // Track how many attachments were copied from the active template
    let templateAttachmentError = null;
    const TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS = 10000; // Missing S3 attachments need more read time than the default 5s toast
    let isApplicationEmailContext = true; // Flag to track if we're in application email or template preview context
    let cachedTemplates = null; // Cache templates globally
    let scheduleState = {
        currentMonth: new Date().getMonth(),
        currentYear: new Date().getFullYear(),
        selectedDate: null,
        selectedTime: null
    };


    function bindUIEvents() {
        // Remove any existing event handlers to prevent duplicates
        UIElements.btnNewEmail.off('click');
        UIElements.btnSend.off('click');
        UIElements.btnSave.off('click');
        UIElements.btnDiscard.off('click');
        UIElements.btnSendClose.off('click');
        UIElements.btnConfirmSend.off('click');
        UIElements.btnCancelEmail.off('click');
        UIElements.btnTemplateCancel.off('click');
        UIElements.btnTemplateModalClose.off('click');
        $('.btn-send-menu').off('click');
        $('.btn-schedule-send-menu').off('click');

        // #EmailForm contains a type="submit" button (#btn-send-top). Clicking it is safely intercepted by
        // handleSendEmail's preventDefault(), but pressing Enter in a single-line field (To/From/CC/BCC/Subject)
        // triggers the browser's *implicit* form submission directly, bypassing that click handler entirely.
        // Every real Save/Send path here is already JS/AJAX-driven, so a native submit of this form is never
        // correct — block it outright. This matters more now that this form can end up nested inside another
        // <form> (the bulk-send modal's own form) when this widget is reused there; nested forms are invalid
        // HTML, and an unhandled native submit in that context would be especially disruptive.
        UIElements.emailForm.off('submit.emailWidgetGuard').on('submit.emailWidgetGuard', function (e) {
            e.preventDefault();
        });

        // Bind button handlers
        UIElements.btnNewEmail.on('click', function (e) {
            e.preventDefault();
            handleNewEmail(false).catch(error => {
                console.error('Failed to initialize new email:', error);
                abp.notify.error('Failed to create email draft. Please try again.');
            });
        });
        UIElements.btnSend.on('click', handleSendEmail);
        UIElements.btnSave.on('click', handleSaveEmail);
        UIElements.btnDiscard.on('click', handleDiscardEmail);
        UIElements.btnSendClose.on('click', handleCloseEmail);

        // Send dropdown menu items
        $('.btn-send-menu').on('click', function (e) {
            e.preventDefault();
            handleSendEmail(e);
        });

        $('.btn-schedule-send-menu').on('click', function (e) {
            e.preventDefault();
            // Reset schedule state and open modal
            scheduleState.currentMonth = new Date().getMonth();
            scheduleState.currentYear = new Date().getFullYear();
            scheduleState.selectedDate = null;
            scheduleState.selectedTime = null;
            openScheduleModal(scheduleState);
        });

        UIElements.btnConfirmSend.on('click', handleConfirmSendEmail);
        UIElements.btnCancelEmail.on('click', handleCancelEmailSend);
        UIElements.btnTemplateCancel.on('click', closeTemplateSelectionModal);
        UIElements.btnTemplateModalClose.on('click', closeTemplateSelectionModal);
        UIElements.templateSelectionDropdown.on('change', handleTemplateSelection);
        UIElements.inputEmailSubject.on('change', handleKeyUpTrim);
        UIElements.inputEmailFrom.on('change', handleKeyUpTrim);
        UIElements.inputEmailCC.on('change', handleKeyUpTrim);
        UIElements.inputEmailBCC.on('change', handleKeyUpTrim);
        UIElements.inputEmailBody.on('change', handleKeyUpTrim);
        UIElements.inputEmailTo.on('change', validateEmailTo);
        UIElements.inputEmailCC.on('change', validateEmailCC);
        UIElements.inputEmailBCC.on('change', validateEmailBCC);

        // Add real-time validation on input event (as user types) - show errors without toast
        UIElements.inputEmailTo.on('input', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailToField, false, false, false); // showToast=false, onlyShowErrorsIfHasContent=false
        });
        UIElements.inputEmailCC.on('input', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailCC[0], false, false, false);
        });
        UIElements.inputEmailBCC.on('input', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailBCC[0], false, false, false);
        });

        // Add blur event handler to validate and show errors when leaving field
        UIElements.inputEmailTo.on('blur', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailToField, false, false, false); // showToast=false
        });
        UIElements.inputEmailCC.on('blur', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailCC[0], false, false, false);
        });
        UIElements.inputEmailBCC.on('blur', function () {
            validateEmailFieldWithOptions(UIElements.inputEmailBCC[0], false, false, false);
        });

        UIElements.inputEmailTo.on('input', handleDraftChange);
        UIElements.inputEmailTo.on('change', handleDraftChange);
        UIElements.inputEmailCC.on('input', handleDraftChange);
        UIElements.inputEmailCC.on('change', handleDraftChange);
        UIElements.inputEmailBCC.on('input', handleDraftChange);
        UIElements.inputEmailBCC.on('change', handleDraftChange);
        UIElements.inputEmailFrom.on('input', handleDraftChange);
        UIElements.inputEmailFrom.on('change', handleDraftChange);
        UIElements.inputEmailSubject.on('input', handleDraftChange);
        UIElements.inputEmailSubject.on('change', handleDraftChange);
        UIElements.inputEmailBody.on('input', handleDraftChange);
        UIElements.inputEmailBody.on('change', handleDraftChange);

        // BCC button and input handlers
        UIElements.btnShowBCC.on('click', handleShowBCC);
        UIElements.inputEmailBCC.on('input', toggleBCCVisibility);
        UIElements.inputEmailBCC.on('change', toggleBCCVisibility);

        bindDelayModeEvents();

        $('.details-scrollable').off('scroll.emailWidget').on('scroll.emailWidget', function () {
            $('.tox-toolbar__overflow').hide();
        });

        // Initialize BCC visibility on load
        toggleBCCVisibility();
    }

    init();

    function initializeValidator() {
        UIElements.emailForm.validate({
            errorClass: 'field-validation-error',
            validClass: 'field-validation-valid',
            highlight: function (element, errorClass, validClass) {
                $(element).addClass('input-validation-error').removeClass(validClass);
                if (element.id === 'EmailFrom') {
                    $(element).nextAll('.select2-container').first()
                        .find('.select2-selection--single')
                        .addClass('input-validation-error');
                }
            },
            unhighlight: function (element, errorClass, validClass) {
                $(element).removeClass('input-validation-error').addClass(validClass);
                if (element.id === 'EmailFrom') {
                    $(element).nextAll('.select2-container').first()
                        .find('.select2-selection--single')
                        .removeClass('input-validation-error');
                }
            },
            errorPlacement: function (error, element) {
                const select2Container = element.nextAll('.select2-container').first();
                const validationTarget = element.attr('id') === 'EmailFrom' && select2Container.length
                    ? select2Container
                    : element;
                let errorSpan = validationTarget.siblings('.field-validation-error').first();
                if (errorSpan.length === 0) {
                    errorSpan = $('<span class="field-validation-error"></span>').insertAfter(validationTarget);
                }
                errorSpan.text(error.text());
            }
        });
    }

    function init() {
        bindUIEvents();
        initializeValidator();
        defaultValues.emailTo = UIElements.inputOriginalEmailTo.val();
        defaultValues.emailFrom = UIElements.inputOriginalEmailFrom.val();
        defaultValues.emailCC = UIElements.inputOriginalEmailCC.val() || '';
        defaultValues.emailBCC = UIElements.inputOriginalEmailBCC.val() || '';
        initializeSenderAddressSelector();
        loadActiveSenderAddresses();
        void preloadTemplates(); // Pre-fetch templates on page load
        initTemplateDetails().catch(error => {
            console.error('Failed to initialize email template details:', error);
            abp.notify.error('Failed to load email template details. Please try again.');
        });
        $('#templateTextContainer').hide();
        $('#scheduled-delay-section').hide();
        UIElements.btnSave.hide();
        UIElements.btnSend.hide();
        UIElements.btnSendDropdown.hide();
        UIElements.btnDiscard.hide();
        UIElements.btnSendClose.hide();
    }

    function initializeSenderAddressSelector() {
        if (UIElements.inputEmailFrom.length && $.fn?.select2) {
            UIElements.inputEmailFrom.select2({
                theme: 'bootstrap-5',
                width: '100%',
                tags: true,
                allowClear: true,
                placeholder: 'Select or enter a from address'
            });
        }
    }

    function setEmailFromAddress(address) {
        const normalizedAddress = typeof address === 'string' ? address.trim() : '';
        if (!normalizedAddress) {
            UIElements.inputEmailFrom.val(null).trigger('change');
            return;
        }

        const matchingOption = UIElements.inputEmailFrom.find('option').filter(function () {
            return ($(this).val() || '').trim().toLowerCase() === normalizedAddress.toLowerCase();
        }).first();

        if (matchingOption.length) {
            UIElements.inputEmailFrom.val(matchingOption.val()).trigger('change');
            return;
        }

        $('<option>')
            .val(normalizedAddress)
            .text(normalizedAddress)
            .appendTo(UIElements.inputEmailFrom);
        UIElements.inputEmailFrom.val(normalizedAddress).trigger('change');
    }

    function loadActiveSenderAddresses() {
        if (!UIElements.inputEmailFrom.length || typeof unity === 'undefined' ||
            !unity.notifications?.emailAddresses?.emailAddressConfigurations) {
            return;
        }

        unity.notifications.emailAddresses.emailAddressConfigurations.getList().then(function (addresses) {
            const activeEmailAddresses = addresses.filter(address => address.isActive);
            const currentAddress = UIElements.inputEmailFrom.val() || UIElements.inputOriginalEmailFrom.val();
            const defaultAddress = activeEmailAddresses.find(address => address.isDefault)?.emailAddress || '';
            const isNewEmail = !UIElements.inputEmailId.val();
            const selectedAddress = isNewEmail ? defaultAddress : currentAddress || defaultAddress;

            UIElements.inputEmailFrom.find('option:not(:first)').remove();
            activeEmailAddresses.forEach(address => {
                $('<option>').val(address.emailAddress).text(address.emailAddress).appendTo(UIElements.inputEmailFrom);
            });
            if (selectedAddress && !activeEmailAddresses.some(address => address.emailAddress === selectedAddress)) {
                $('<option>').val(selectedAddress).text(selectedAddress).appendTo(UIElements.inputEmailFrom);
            }
            setEmailFromAddress(selectedAddress);
            const resolvedAddress = UIElements.inputEmailFrom.val() || '';
            UIElements.inputOriginalEmailFrom.val(resolvedAddress);
            defaultValues.emailFrom = resolvedAddress;
        }).catch(function (error) {
            console.warn('Failed to load active sender addresses:', error);
        });
    }

    async function initTemplateDetails() {
        // Ownerless system emails (e.g. FSB payment batches) have no application to load.
        const hasApplication = UIElements.applicationId && UIElements.applicationId !== emptyGuid;
        applicationDetails = isApplicantEmail || !hasApplication ? null : await loadApplicationDetails();
        mappingConfig = await getTemplateVariables();
    }

    function disableEmail() {
        UIElements.btnSend.prop('disabled', true);
        UIElements.btnSendDropdown.prop('disabled', true);
        UIElements.btnSave.prop('disabled', true);
        UIElements.btnDiscard.prop('disabled', true);
        UIElements.inputEmailTo.prop('disabled', true);
        UIElements.inputEmailCC.prop('disabled', true);
        UIElements.inputEmailBCC.prop('disabled', true);
        UIElements.inputEmailFrom.prop('disabled', true);
        UIElements.inputEmailSubject.prop('disabled', true);
        UIElements.inputEmailBody.prop('disabled', true);

        // Make TinyMCE read-only if it exists
        const editor = tinymce.get('EmailBody');
        editor?.mode.set('readonly');
    }

    function enableEmail() {
        UIElements.btnSend.prop('disabled', !!templateAttachmentError);
        UIElements.btnSendDropdown.prop('disabled', !!templateAttachmentError);
        UIElements.btnSave.prop('disabled', false);
        UIElements.btnDiscard.prop('disabled', false);
        UIElements.inputEmailTo.prop('disabled', false);
        UIElements.inputEmailCC.prop('disabled', false);
        UIElements.inputEmailBCC.prop('disabled', false);
        UIElements.inputEmailFrom.prop('disabled', false);
        UIElements.inputEmailSubject.prop('disabled', false);
        UIElements.inputEmailBody.prop('disabled', false);

        // Make TinyMCE editable if it exists
        const editor = tinymce.get('EmailBody');
        editor?.mode.set('design');
    }

    function validateScheduleDate() {
        const dateStr = UIElements.scheduleDateInput.val();
        // Clear any previous validation messages and error toasts
        UIElements.scheduleDateValidation.removeClass('text-success').removeClass('text-danger').text('').hide();

        if (dateStr?.length === 10) {
            const [month, day, year] = dateStr.split('/').map(Number);
            if (isValidDate(month, day, year)) {
                scheduleState.selectedDate = new Date(year, month - 1, day);
                scheduleState.currentMonth = month - 1;
                scheduleState.currentYear = year;
                renderCalendarGrid(scheduleState);
                UIElements.scheduleDateValidation.text('✓ Valid date').removeClass('text-danger').addClass('text-success').show();
            } else {
                const errorMsg = '✗ Invalid date';
                UIElements.scheduleDateValidation.text(errorMsg).removeClass('text-success').addClass('text-danger').show();
                showValidationErrorToast([errorMsg]);
            }
        } else if (dateStr) {
            const errorMsg = '✗ Invalid date format (use MM/DD/YYYY)';
            UIElements.scheduleDateValidation.text(errorMsg).removeClass('text-success').addClass('text-danger').show();
            showValidationErrorToast([errorMsg]);
        } else {
            UIElements.scheduleDateValidation.hide();
        }
    }

    function navigateCalendarMonth(direction) {
        scheduleState.currentMonth += direction;
        if (scheduleState.currentMonth < 0) {
            scheduleState.currentMonth = 11;
            scheduleState.currentYear--;
        } else if (scheduleState.currentMonth > 11) {
            scheduleState.currentMonth = 0;
            scheduleState.currentYear++;
        }
        renderCalendarGrid(scheduleState);
    }

    function formatScheduleDateInput(rawValue) {
        let val = rawValue.replaceAll(/\D/, '');
        if (val.length > 8) val = val.substring(0, 8);
        if (val.length >= 2) {
            val = val.substring(0, 2) + '/' + val.substring(2);
        }
        if (val.length >= 5) {
            val = val.substring(0, 5) + '/' + val.substring(5);
        }
        return val;
    }

    function handleScheduleDateInputChange() {
        const val = formatScheduleDateInput(UIElements.scheduleDateInput.val());
        UIElements.scheduleDateInput.val(val);

        // Validate immediately when a complete date is entered (MM/DD/YYYY = 10 chars)
        if (val.length === 10) {
            validateScheduleDate();
        } else if (val.length < 10 && val.length > 0) {
            // Clear validation messages while user is still typing an incomplete date
            UIElements.scheduleDateValidation.hide();
        }
    }

    function bindDelayModeEvents() {
        // Use global scheduleState
        scheduleState.currentMonth = new Date().getMonth();
        scheduleState.currentYear = new Date().getFullYear();
        scheduleState.selectedDate = null;
        scheduleState.selectedTime = null;

        // Initialize time dropdown with 30-minute intervals
        initializeTimeDropdown();

        // Open modal
        UIElements.btnOpenScheduleModal.on('click', function () {
            openScheduleModal(scheduleState);
        });

        // Close modal
        UIElements.btnScheduleModalClose.on('click', function () {
            closeScheduleModal();
        });
        UIElements.btnScheduleCancel.on('click', function () {
            closeScheduleModal();
        });
        UIElements.scheduleModalBackdrop.on('click', function () {
            closeScheduleModal();
        });

        // Calendar navigation
        UIElements.btnCalendarPrev.on('click', function () {
            navigateCalendarMonth(-1);
        });

        UIElements.btnCalendarNext.on('click', function () {
            navigateCalendarMonth(1);
        });

        // Date input two-way binding with input masking for MM/DD/YYYY
        UIElements.scheduleDateInput.on('input', function () {
            handleScheduleDateInputChange();
        });

        UIElements.scheduleDateInput.on('blur', function () {
            validateScheduleDate();
        });

        // Time dropdown
        UIElements.scheduleTimeSelect.on('change', function () {
            scheduleState.selectedTime = UIElements.scheduleTimeSelect.val();
            UIElements.scheduleModalValidation.hide();
        });

        // Confirm button
        UIElements.btnScheduleConfirm.on('click', function () {
            confirmScheduleDateTime(scheduleState);
        });

        // Clear button
        UIElements.btnClearSchedule.on('click', function () {
            clearScheduleValue();
        });


    }

    function initializeTimeDropdown() {
        const times = [];
        for (let hour = 0; hour < 24; hour++) {
            for (let minute = 0; minute < 60; minute += 30) {
                const ampm = hour >= 12 ? 'PM' : 'AM';
                const displayHour = hour % 12 === 0 ? 12 : hour % 12;
                const timeStr = `${displayHour.toString().padStart(2, '0')}:${minute.toString().padStart(2, '0')} ${ampm}`;
                const timeValue = `${hour.toString().padStart(2, '0')}:${minute.toString().padStart(2, '0')}`;
                times.push({ label: timeStr, value: timeValue });
            }
        }

        UIElements.scheduleTimeSelect.empty().append('<option value="">Select a time</option>');
        times.forEach(t => {
            UIElements.scheduleTimeSelect.append(`<option value="${t.value}">${t.label}</option>`);
        });
    }

    function getMaxScheduleDate() {
        const max = new Date();
        max.setFullYear(max.getFullYear() + 50);
        return max;
    }

    function renderCalendarGrid(state) {
        // Update header
        const monthNames = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
        UIElements.calendarMonthYear.text(`${monthNames[state.currentMonth]} ${state.currentYear}`);

        // Clear grid
        UIElements.scheduleCalendarGrid.empty();

        // Day headers
        const dayHeaders = ['S', 'M', 'T', 'W', 'T', 'F', 'S'];
        dayHeaders.forEach(day => {
            UIElements.scheduleCalendarGrid.append(`<div class="calendar-day-header">${day}</div>`);
        });

        // Get first day of month and number of days
        const firstDay = new Date(state.currentYear, state.currentMonth, 1).getDay();
        const daysInMonth = new Date(state.currentYear, state.currentMonth + 1, 0).getDate();
        const today = new Date();
        today.setHours(0, 0, 0, 0);
        const maxDate = getMaxScheduleDate();
        maxDate.setHours(0, 0, 0, 0);

        // Add empty cells for days before month starts
        for (let i = 0; i < firstDay; i++) {
            UIElements.scheduleCalendarGrid.append('<div></div>');
        }

        // Add day cells
        for (let day = 1; day <= daysInMonth; day++) {
            const cellDate = new Date(state.currentYear, state.currentMonth, day);
            cellDate.setHours(0, 0, 0, 0);
            const isPast = cellDate < today;
            const isFuture = cellDate > maxDate;
            const isToday = cellDate.getTime() === today.getTime();
            const isSelected = state.selectedDate?.getTime() === cellDate.getTime();

            let classes = 'calendar-day';
            if (isPast) classes += ' past';
            if (isFuture) classes += ' past';
            if (isToday) classes += ' today';
            if (isSelected) classes += ' selected';

            const $dayCell = $(`<div class="${classes}">${day}</div>`);

            if (!isPast && !isFuture) {
                $dayCell.on('click', function () {
                    // Clear error immediately when user clicks a date
                    UIElements.scheduleDateValidation.removeClass('text-success').removeClass('text-danger').text('').hide();

                    state.selectedDate = new Date(state.currentYear, state.currentMonth, day);
                    const month = (state.currentMonth + 1).toString().padStart(2, '0');
                    const dayStr = day.toString().padStart(2, '0');
                    UIElements.scheduleDateInput.val(`${month}/${dayStr}/${state.currentYear}`);
                    validateScheduleDate();
                    renderCalendarGrid(state);
                });
            }

            UIElements.scheduleCalendarGrid.append($dayCell);
        }
    }

    function openScheduleModal(state) {
        // Show modal and backdrop first
        UIElements.scheduleModalBackdrop.show();
        UIElements.scheduleModal.addClass('active');

        // Bind Escape key only when modal is open
        $(document).off('keydown.scheduleModal').on('keydown.scheduleModal', function (e) {
            if (e.key === 'Escape') {
                closeScheduleModal();
            }
        });

        // Pre-populate with existing value if set, otherwise default to today
        const existing = UIElements.inputSendOnDateTime.val();
        if (existing) {
            const existingDateTime = luxon.DateTime.fromISO(existing, { zone: 'utc' }).setZone(BC_PERMANENT_DST_ZONE);
            const bcPstDate = existingDateTime.isValid ? existingDateTime.toJSDate() : new Date(existing);
            state.selectedDate = bcPstDate;
            state.currentMonth = bcPstDate.getMonth();
            state.currentYear = bcPstDate.getFullYear();
            const month = (bcPstDate.getMonth() + 1).toString().padStart(2, '0');
            const day = bcPstDate.getDate().toString().padStart(2, '0');
            UIElements.scheduleDateInput.val(`${month}/${day}/${bcPstDate.getFullYear()}`);
            const hour = bcPstDate.getHours().toString().padStart(2, '0');
            const minute = bcPstDate.getMinutes().toString().padStart(2, '0');
            UIElements.scheduleTimeSelect.val(`${hour}:${minute}`);
            state.selectedTime = `${hour}:${minute}`;
        } else {
            // Default to today + 1 day at 9:00 AM
            const tomorrow = new Date();
            tomorrow.setDate(tomorrow.getDate() + 1);
            tomorrow.setHours(9, 0, 0, 0);

            state.selectedDate = tomorrow;
            state.currentMonth = tomorrow.getMonth();
            state.currentYear = tomorrow.getFullYear();

            const month = (tomorrow.getMonth() + 1).toString().padStart(2, '0');
            const day = tomorrow.getDate().toString().padStart(2, '0');
            UIElements.scheduleDateInput.val(`${month}/${day}/${tomorrow.getFullYear()}`);
            UIElements.scheduleTimeSelect.val('09:00');
            state.selectedTime = '09:00';
        }

        // Use setTimeout to ensure modal is visible before rendering
        setTimeout(function () {
            renderCalendarGrid(state);
            UIElements.scheduleModalValidation.hide();
            UIElements.scheduleDateValidation.hide();
            UIElements.scheduleDateInput.focus();
        }, 100);
    }

    function closeScheduleModal() {
        UIElements.scheduleModal.removeClass('active');
        UIElements.scheduleModalBackdrop.hide();
        $(document).off('keydown.scheduleModal');
        // Clear modal validation message
        UIElements.scheduleModalValidation.hide();
    }

    function confirmScheduleDateTime(state) {
        if (!state.selectedDate || !state.selectedTime) {
            const errorMsg = 'Please select both a date and time.';
            UIElements.scheduleModalValidation.text(errorMsg).show();
            showValidationErrorToast([errorMsg]);
            return; // Keep modal open on validation error
        }

        // Build selected date/time in BC Pacific timezone.
        const [hours, minutes] = state.selectedTime.split(':').map(Number);
        const bcSelection = luxon.DateTime.fromObject(
            {
                year: state.selectedDate.getFullYear(),
                month: state.selectedDate.getMonth() + 1,
                day: state.selectedDate.getDate(),
                hour: hours,
                minute: minutes,
                second: 0,
                millisecond: 0
            },
            { zone: BC_PERMANENT_DST_ZONE }
        );

        if (!bcSelection.isValid) {
            const errorMsg = 'Invalid date/time selection.';
            UIElements.scheduleModalValidation.text(errorMsg).show();
            showValidationErrorToast([errorMsg]);
            return;
        }

        // Validate future date/time
        const now = luxon.DateTime.now().setZone(BC_PERMANENT_DST_ZONE);
        if (bcSelection <= now) {
            const errorMsg = 'Please select a future date and time.';
            UIElements.scheduleModalValidation.text(errorMsg).show();
            showValidationErrorToast([errorMsg]);
            return; // Keep modal open on validation error
        }

        // Validate max date (50 years from today)
        const maxDate = getMaxScheduleDate();
        if (bcSelection.toJSDate() > maxDate) {
            const errorMsg = 'Please select a date within 50 years from today.';
            UIElements.scheduleModalValidation.text(errorMsg).show();
            showValidationErrorToast([errorMsg]);
            return; // Keep modal open on validation error
        }

        // Convert BC Pacific wall time to UTC for storage/submission.
        const utcIso = bcSelection.toUTC().toISO({ suppressMilliseconds: true });

        // Commit to hidden field
        UIElements.inputSendOnDateTime.val(utcIso);

        // Display in BC Pacific timezone.
        const formattedDate = bcSelection.toFormat('yyyy-MM-dd');
        const formattedTime = bcSelection.toFormat('h:mm a');
        UIElements.sendOnDisplay.text(`${formattedDate}, ${formattedTime}`);
        UIElements.btnClearSchedule.show();
        $('#scheduled-label-container').addClass('show');
        $('#scheduled-delay-section').show();
        UIElements.delayDateTimeValidation.hide();
        closeScheduleModal();
    }



    function updateScheduledDateDisplay() {
        const dateTimeValue = UIElements.inputSendOnDateTime.val();
        if (dateTimeValue) {
            // Stored value is UTC; render in BC Pacific timezone.
            const dt = luxon.DateTime.fromISO(dateTimeValue, { zone: 'utc' }).setZone(BC_PERMANENT_DST_ZONE);
            if (dt.isValid) {
                UIElements.sendOnDisplay.text(`${dt.toFormat('yyyy-MM-dd')}, ${dt.toFormat('h:mm a')}`);
            } else {
                UIElements.sendOnDisplay.text('');
            }
            UIElements.btnClearSchedule.show();
            $('#scheduled-label-container').addClass('show');
            $('#scheduled-delay-section').show();
        } else {
            UIElements.sendOnDisplay.text('');
            UIElements.btnClearSchedule.hide();
            $('#scheduled-label-container').removeClass('show');
            $('#scheduled-delay-section').hide();
        }
    }

    function clearScheduleValue() {
        UIElements.inputSendOnDateTime.val('');
        UIElements.sendOnDisplay.text('');
        UIElements.btnClearSchedule.hide();
        $('#scheduled-label-container').removeClass('show');
        $('#scheduled-delay-section').hide();
        UIElements.delayDateTimeValidation.hide();
        UIElements.scheduleDateInput.val('');
        UIElements.scheduleTimeSelect.val('');
    }

    function closeEmailFormUI() {
        // Close any open dropdowns
        const dropdownIds = ['btn-send-dropdown'];
        dropdownIds.forEach(id => {
            bootstrap.Dropdown.getInstance(document.getElementById(id))?.hide();
        });

        // Clear all validation errors
        UIElements.emailForm.find('.input-validation-error').removeClass('input-validation-error').addClass('field-validation-valid');
        UIElements.emailForm.find('.field-validation-error').html('').removeClass('field-validation-error').addClass('field-validation-valid');

        // Reset jQuery validator state
        const validator = UIElements.emailForm.validate();
        validator?.resetForm();


        $('#modal-content, #modal-background').removeClass('active');
        UIElements.emailForm.removeClass('active');
        $('#EmailTemplateName').val('');
        UIElements.btnNewEmail.removeClass('hide');
        UIElements.alertEmailReadonly.removeClass('hide');
        UIElements.emailForm.trigger("reset");
        clearScheduleValue();
        $('#email-attachments-section').hide();
        enableEmail();
        UIElements.btnSave.hide();
        UIElements.btnSend.hide();
        UIElements.btnSendDropdown.hide();
        UIElements.btnDiscard.hide();
        UIElements.btnSendClose.hide();
        UIElements.bccInputRow.removeClass('show');
        UIElements.btnShowBCC.removeClass('hide');

        // Clear the stored selected email data when form is closed
        selectedEmailData = null;

        // Reset draft viewing flag
        isViewingDraft = false;
        setDraftHasUnsavedChanges(false);
    }

    function handleCloseEmail() {
        if (isNewEmailDraft && newDraftId) {
            $.ajax({ url: `/api/app/email-notification/${newDraftId}/email`, type: 'DELETE' })
                .catch(e => console.warn('Failed to delete draft on close:', e));
            isNewEmailDraft = false;
            newDraftId = null;
        }
        activeTemplateId = null;
        originalTemplateState = { name: '', id: '' };
        activeTemplateAttachmentCount = 0;
        templateAttachmentError = null;
        closeEmailFormUI();
    }

    async function handleDiscardEmail(e) {
        e?.preventDefault();
        if (isDiscardingDraft) {
            return;
        }

        if (isNewEmailDraft && newDraftId) {
            await discardNewEmailDraft();
            return;
        }

        restoreEmailDraft();
    }

    async function discardNewEmailDraft() {
        isDiscardingDraft = true;
        disableEmail();
        UIElements.emailForm.find('fieldset').prop('disabled', true);
        abp.ui.setBusy();
        let draftDeleted = false;
        try {
            await $.ajax({
                url: `/api/app/email-notification/${newDraftId}/email`,
                type: 'DELETE'
            });
            draftDeleted = true;
            // Never leave a deleted ID available to Save, Send, or attachment uploads.
            UIElements.inputEmailId.val('');
            isNewEmailDraft = false;
            newDraftId = null;

            const draftId = await initializeDraft(UIElements.applicationId);
            UIElements.inputEmailId.val(draftId);
            isNewEmailDraft = true;
            newDraftId = draftId;
            selectedEmailData = null;

            UIElements.inputEmailTo.val('');
            UIElements.inputEmailCC.val('');
            UIElements.inputEmailBCC.val('');
            setEmailFromAddress('');
            UIElements.inputEmailSubject.val('');
            UIElements.inputEmailBody.val('');
            tinymce.get('EmailBody')?.setContent('');
            UIElements.inputOriginalEmailTo.val('');
            UIElements.inputOriginalEmailCC.val('');
            UIElements.inputOriginalEmailBCC.val('');
            UIElements.inputOriginalEmailFrom.val('');
            UIElements.inputOriginalEmailSubject.val('');
            UIElements.inputOriginalEmailBody.val('');
            // Clearing the selection must not request a template with an empty ID.
            $('#EmailTemplate').val('');
            $('#EmailTemplateName').val('');
            activeTemplateId = null;
            originalTemplateState = { name: '', id: '' };
            activeTemplateAttachmentCount = 0;
            setTemplateAttachmentError(null);
            updateSelectedTemplateLabel('', '');
            clearScheduleValue();
            resetValidationErrors();
            toggleBCCVisibility();
            $('#email_attachment_upload').val('');
            // The table's AJAX callback captures its draft ID, so it must be rebound.
            initEmailAttachmentsTable(draftId, true);
            abp.notify.success('Changes discarded', 'Email Reset');
        } catch {
            if (draftDeleted) {
                handleCloseEmail();
                abp.notify.error(l('Email:ReplacementDraftFailed'));
            } else {
                // Keep the current draft and its contents available if deletion failed.
                abp.notify.error(l('Email:DiscardFailed'));
            }
        } finally {
            isDiscardingDraft = false;
            UIElements.emailForm.find('fieldset').prop('disabled', false);
            enableEmail();
            handleDraftChange();
            abp.ui.clearBusy();
        }
    }

    function restoreEmailDraft() {
        setTemplateAttachmentError(null);
        if (selectedEmailData) {
            restoreSelectedEmailFields();
        } else {
            restoreOriginalEmailFields();
        }

        const originalTemplateName = originalTemplateState.name || '';
        const originalTemplateId = originalTemplateState.id || '';
        $('#EmailTemplateName').val(originalTemplateName);
        activeTemplateId = originalTemplateId || null;
        updateSelectedTemplateLabel(originalTemplateName, originalTemplateId);
        resetValidationErrors();
        abp.notify.success('Changes discarded', 'Email Reset');
        handleDraftChange();
    }

    function restoreSelectedEmailFields() {
        UIElements.inputEmailTo.val(selectedEmailData.toAddress);
        UIElements.inputEmailCC.val(selectedEmailData.cc?.replaceAll(',', '; ') ?? '');
        UIElements.inputEmailBCC.val(selectedEmailData.bcc?.replaceAll(',', '; ') ?? '');
        setEmailFromAddress(selectedEmailData.fromAddress);
        UIElements.inputEmailSubject.val(selectedEmailData.subject);

        let body = selectedEmailData.body || '';
        if (!isApplicantEmail && body) {
            body = refreshTodayDateSpans(body);
        }
        UIElements.inputEmailBody.val(body);
        tinymce.get('EmailBody')?.setContent(body);

        if (selectedEmailData.sendOnDateTime) {
            UIElements.inputSendOnDateTime.val(selectedEmailData.sendOnDateTime);
            updateScheduledDateDisplay();
        } else {
            clearScheduleValue();
        }
    }

    function restoreOriginalEmailFields() {
        UIElements.inputEmailTo.val(UIElements.inputOriginalEmailTo.val());
        UIElements.inputEmailCC.val(UIElements.inputOriginalEmailCC.val());
        UIElements.inputEmailBCC.val(UIElements.inputOriginalEmailBCC.val());
        setEmailFromAddress(UIElements.inputOriginalEmailFrom.val());
        UIElements.inputEmailSubject.val(UIElements.inputOriginalEmailSubject.val());
        const body = UIElements.inputOriginalEmailBody.val() || '';
        UIElements.inputEmailBody.val(body);
        tinymce.get('EmailBody')?.setContent(body);
        clearScheduleValue();
    }

    function handleCancelEmailSend() {
        $('#modal-content, #modal-background').removeClass('active');
    }


    function resetEmailBody() {
        const id = 'EmailBody';

        // 1. Remove any existing editor instance
        if (tinymce.get(id)) {
            tinymce.get(id).remove();
        }

        // 2. Clear the underlying <textarea>
        $('#' + id).val('');           // ← this line prevents the old HTML from coming back
    }

    async function initializeDraft(applicationId) {
        if (isApplicantEmail) {
            const emailService = unity?.grantManager?.notifications?.email;
            if (emailService?.initializeApplicantDraft) {
                return await emailService.initializeApplicantDraft(applicantId);
            }
            return await $.ajax({
                url: `/api/app/email/initialize-applicant-draft?applicantId=${encodeURIComponent(applicantId)}`,
                type: 'POST'
            });
        }
        const emailNotificationService = unity?.notifications?.emailNotifications?.emailNotification;

        if (emailNotificationService?.initializeDraft) {
            return await emailNotificationService.initializeDraft(applicationId);
        }

        return await $.ajax({
            url: `/api/app/email-notification/initialize-draft?applicationId=${applicationId}`,
            type: 'POST'
        });
    }

    function closeTemplateSelectionModal() {
        UIElements.templateModalBackdrop.hide();
        UIElements.templateModal.hide();
        UIElements.templateSelectionDropdown.val('');
    }

    function getTemplateIdUrlSegment(templateId) {
        // Template IDs may come from a dropdown or response; only GUIDs may enter a URL path.
        const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
        if (typeof templateId !== 'string' || templateId.length !== 36 || !guidPattern.test(templateId)) {
            throw new TypeError(l('Email:InvalidTemplateId'));
        }
        return encodeURIComponent(templateId);
    }

    async function validateTemplateAttachments(templateId) {
        try {
            const templateIdSegment = getTemplateIdUrlSegment(templateId);
            await $.ajax({
                url: `/api/form-notifications/email-template/${templateIdSegment}/validate-attachments`,
                type: 'GET'
            });
        } catch (error) {
            error.isTemplateAttachmentValidationError = true;
            throw error;
        }
    }

    async function copyTemplateAttachments(templateId, emailLogId) {
        try {
            const templateIdSegment = getTemplateIdUrlSegment(templateId);
            const response = await $.ajax({
                url: `/api/form-notifications/email-template/${templateIdSegment}/copy-attachments`,
                type: 'POST',
                data: JSON.stringify({ emailLogId: emailLogId }),
                contentType: 'application/json'
            });
            return response?.attachmentCount || 0;
        } catch (error) {
            error.isTemplateAttachmentError = true;
            throw error;
        }
    }

    function getAttachmentErrorMessage(error, fallbackMessage) {
        const responseMessage = error?.responseJSON?.error?.message
            || error?.responseJSON?.message;
        if (responseMessage) {
            return responseMessage;
        }

        if (typeof error?.responseText === 'string' && error.responseText.trim()) {
            try {
                const parsedResponse = JSON.parse(error.responseText);
                const parsedMessage = parsedResponse?.error?.message || parsedResponse?.message;
                if (parsedMessage) {
                    return parsedMessage;
                }
            } catch {
                const plainText = error.responseText.trim();
                if (plainText.startsWith('One or more email attachments cannot be found:')
                    || plainText.startsWith('This template contains attachments that cannot be found:')) {
                    return plainText;
                }
            }
        }

        return fallbackMessage;
    }

    function setTemplateAttachmentError(message) {
        templateAttachmentError = message || null;
        UIElements.btnSend.prop('disabled', !!templateAttachmentError);
        UIElements.btnSendDropdown.prop('disabled', !!templateAttachmentError);
    }

    function populateTemplatesSelectOptions($select, templates) {
        const $placeholder = $select.find('option[value=""]').first();

        // Always rebuild non-placeholder options to avoid duplicate entries.
        $select.find('option').not($placeholder).remove();

        const seenTemplateIds = new Set();
        [...templates]
            .sort((left, right) => {
                const leftName = (left.name || left.Name || 'Unnamed Template').trim();
                const rightName = (right.name || right.Name || 'Unnamed Template').trim();
                return leftName.localeCompare(rightName, undefined, { sensitivity: 'base' });
            })
            .forEach((template) => {
                const templateName = template.name || template.Name || 'Unnamed Template';
                const templateId = (template.id || template.Id || '').toString();
                if (!templateId || seenTemplateIds.has(templateId)) {
                    return;
                }

                seenTemplateIds.add(templateId);

                const $option = $('<option>')
                    .val(templateId)
                    .text(templateName);

                if (activeTemplateId && templateId === activeTemplateId.toString()) {
                    $option.prop('selected', true);
                }

                $option.appendTo($select);
            });
    }

    function hasLoadedTemplateOptions($select) {
        return $select.find('option').toArray().some(option => {
            return ($(option).val() || '').toString().trim() !== '';
        });
    }

    async function ensureTemplatesSelectOptionsLoaded($select) {
        if (hasLoadedTemplateOptions($select)) {
            return;
        }

        let templates = cachedTemplates;
        if (!templates) {
            try {
                templates = await $.ajax({
                    url: `/api/form-notifications/templates?templateType=${templateType}`,
                    type: 'GET'
                });
                cachedTemplates = templates;
            } catch (e) {
                console.error('Failed to fetch templates:', e);
                return;
            }
        }

        if (templates?.length > 0) {
            populateTemplatesSelectOptions($select, templates);
        }
    }

    async function fetchTemplateById(templateId) {
        if (isApplicantEmail) {
            const templateIdSegment = getTemplateIdUrlSegment(templateId);
            return await $.ajax({
                url: `/api/form-notifications/templates/${templateIdSegment}/applicant-preview`,
                type: 'GET',
                data: { applicantId }
            });
        }
        let templates = cachedTemplates;
        if (!templates) {
            try {
                templates = await $.ajax({
                    url: `/api/form-notifications/templates?templateType=${templateType}`,
                    type: 'GET'
                });
                cachedTemplates = templates;
            } catch (e) {
                console.error('Failed to fetch templates:', e);
                abp.notify.error('Failed to apply template.');
                return null;
            }
        }
        return templates.find(t => t.id === templateId || t.Id === templateId);
    }

    function updateSelectedTemplateLabel(templateName, templateId) {
        const normalizedTemplateName = normalizeTemplateName(templateName);
        const dropdownLabel = normalizedTemplateName || 'Templates';
        const selectedTemplateValue = (templateId || activeTemplateId || '').toString();

        const $templateNameInput = $('#EmailTemplateName');
        if ($templateNameInput.length) {
            $templateNameInput.val(normalizedTemplateName);
        }

        // Keep the disabled placeholder option text in sync with the selected template.
        $('.templates-select').each(function () {
            const $select = $(this);
            let $placeholder = $select.find('option[value=""]').first();

            if (!$placeholder.length) {
                $placeholder = $('<option>')
                    .val('')
                    .prependTo($select);
            }

            $placeholder
                .text(dropdownLabel)
                .prop('disabled', true)
                .prop('hidden', true);

            // Never delete template options; hide only the currently selected one.
            // This avoids list shrinking and allows previously selected options to reappear.
            $select.find('option').not($placeholder).each(function () {
                const $option = $(this);
                const optionText = ($option.text() || '').trim();
                const optionValue = ($option.val() || '').toString();
                const matchesByValue = !!selectedTemplateValue && optionValue === selectedTemplateValue;
                const matchesByName = !!normalizedTemplateName && optionText === normalizedTemplateName;

                $option.prop('hidden', matchesByValue || matchesByName);
            });

            if (!$select.val()) {
                $placeholder.prop('selected', true);
            }
        });

        const $labelContainer = (typeof getSelectedTemplateLabelContainer === 'function')
            ? getSelectedTemplateLabelContainer()
            : $('.selected-template-label-container').first();

        if (!$labelContainer.length) {
            return;
        }

        const $existingLabel = $labelContainer.find('.template-label-text');

        if (!normalizedTemplateName) {
            $existingLabel.remove();
            return;
        }

        if ($existingLabel.length) {
            $existingLabel.html(`📄 ${$('<div>').text(normalizedTemplateName).html()}`);
            return;
        }

        const hasPermission = abp.auth.isGranted('SettingManagement.Notifications');
        const $templateLabel = $('<button type="button">')
            .addClass('template-label-text')
            .html(`📄 ${$('<div>').text(normalizedTemplateName).html()}`);

        if (!hasPermission) {
            $templateLabel.addClass('no-permission');
        }

        if (hasPermission) {
            $templateLabel.attr('title', 'Open template in settings')
                .on('click', async function (e) {
                    e.preventDefault();
                    e.stopPropagation();
                    localStorage.setItem('ConfigurationManagement_ActiveMenu', 'notifications-menu-item');
                    localStorage.setItem('notifications-active-tab', 'nav-template-tab');
                    localStorage.setItem('notifications-template-to-select', templateId || activeTemplateId || '');
                    await new Promise(resolve => setTimeout(resolve, 50));
                    window.location.href = '/ConfigurationManagement';
                });
        }

        $labelContainer.empty().append($templateLabel);
    }

    function resolveTemplateRecipientEmails(template) {
        if (!template) {
            return '';
        }

        const directRecipients = [
            template.emailTo,
            template.EmailTo,
            template.toAddress,
            template.ToAddress,
            template.to,
            template.To
        ].find(value => typeof value === 'string' && value.trim());

        if (directRecipients) {
            return directRecipients.trim();
        }

        const recipientCategory = (template.recipientCategory || template.RecipientCategory || '').trim().toLowerCase();
        const recipientIdentifier = (template.recipientIdentifier || template.RecipientIdentifier || '').trim();
        if (!recipientIdentifier) {
            return '';
        }

        const identifiers = recipientIdentifier
            .split(',')
            .map(value => value.trim())
            .filter(Boolean);

        const emails = new Set();
        identifiers.forEach((identifier) => {
            if (validateEmail(identifier)) {
                emails.add(identifier);
                return;
            }

            if (recipientCategory === 'external') {
                if (identifier.toLowerCase() === 'applicationcontact' && applicationDetails?.contactEmail) {
                    emails.add(applicationDetails.contactEmail);
                }

                if (['signingauthority', 'contact2'].includes(identifier.toLowerCase()) && applicationDetails?.contact2Email) {
                    emails.add(applicationDetails.contact2Email);
                }
            }
        });

        return Array.from(emails).join('; ');
    }

    async function resolveTemplateRecipientEmailsFromApi(template, templateId) {
        if (isApplicantEmail) {
            return template?.emailTo || '';
        }
        const localRecipients = resolveTemplateRecipientEmails(template);
        const resolvedTemplateId = (templateId || template?.id || template?.Id || '').toString().trim();
        const applicationId = (UIElements.applicationId || '').toString().trim();

        if (!resolvedTemplateId) {
            return localRecipients;
        }

        try {
            const templateIdSegment = getTemplateIdUrlSegment(resolvedTemplateId);
            const response = await $.ajax({
                url: `/api/form-notifications/templates/${templateIdSegment}/resolved-recipients`,
                type: 'GET',
                data: applicationId ? { applicationId } : {}
            });

            const apiRecipients = (response?.emailTo || response?.EmailTo || '').trim();
            return apiRecipients || localRecipients;
        } catch (e) {
            console.warn('Failed to resolve template recipients from API, using local fallback:', e);
            return localRecipients;
        }
    }

    async function processTemplateBody(body) {
        // Applicant previews are already rendered by the server; saved email content is a snapshot.
        if (isApplicantEmail) {
            return body;
        }
        if (body && applicationDetails && mappingConfig) {
            try {
                const templateData = extractTemplateData(applicationDetails, mappingConfig);
                const template = Handlebars.compile(body);
                const processedBody = template(templateData);
                console.log('Template variables replaced, rendered body length:', processedBody?.length);
                return processedBody;
            } catch (e) {
                console.warn('Failed to process template variables:', e);
            }
        } else {
            console.log('Handlebars processing skipped - applicationDetails or mappingConfig not available');
        }
        return body;
    }

    async function confirmTemplateReplacement() {
        if (!newDraftId) {
            return true;
        }

        let confirmMessage = 'Any changes to the email will be reverted to the template defaults.';
        if (activeTemplateAttachmentCount > 0) {
            confirmMessage += `\n\nThe ${activeTemplateAttachmentCount} attachment${activeTemplateAttachmentCount === 1 ? '' : 's'} copied from the previous template will also be removed.`;
        }

        const confirm = await Swal.fire({
            title: 'Apply Template?',
            text: confirmMessage,
            icon: 'warning',
            showCancelButton: true,
            confirmButtonText: 'Apply Template',
            cancelButtonText: 'Cancel'
        });

        if (!confirm.isConfirmed) {
            return false;
        }

        return true;
    }

    async function applyTemplateParamsToEmail(subject, body, sendFrom, templateName, selectedTemplateId, templateRecipients) {
        const draftId = await handleNewEmail(true, subject, body, sendFrom, templateName, selectedTemplateId);
        activeTemplateId = selectedTemplateId;
        activeTemplateAttachmentCount = 0;
        updateSelectedTemplateLabel(templateName, selectedTemplateId);

        if (isApplicantEmail || templateRecipients) {
            UIElements.inputEmailTo.val(templateRecipients).trigger('change');
            UIElements.inputOriginalEmailTo.val(templateRecipients);
        }

        const attachmentCount = await copyTemplateAttachments(selectedTemplateId, draftId);
        activeTemplateAttachmentCount = attachmentCount;
        setTemplateAttachmentError(null);
        // The template content only exists in the form until the draft is saved.
        setDraftHasUnsavedChanges(true);

        if (emailAttachmentsTable) {
            emailAttachmentsTable.ajax.reload();
        }

        return attachmentCount;
    }

    async function handleTemplateSelection() {
        const selectedTemplateId = UIElements.templateSelectionDropdown.val();

        if (!selectedTemplateId) {
            return;
        }

        closeTemplateSelectionModal();

        try {
            const selectedTemplate = await fetchTemplateById(selectedTemplateId);
            const useUpperCase = !!selectedTemplate?.Id;

            if (!selectedTemplate) {
                abp.notify.error('Selected template not found.');
                return;
            }

            await validateTemplateAttachments(selectedTemplateId);

            console.log('Selected template:', selectedTemplate);

            const { subject, body: initialBody, sendFrom, name: templateName } = extractTemplateValues(selectedTemplate, useUpperCase);
            console.log('Template values - Subject:', subject, 'Body length:', initialBody?.length, 'SendFrom:', sendFrom);

            const body = await processTemplateBody(initialBody);
            const templateRecipients = await resolveTemplateRecipientEmailsFromApi(selectedTemplate, selectedTemplateId);

            const shouldContinue = await confirmTemplateReplacement();
            if (!shouldContinue) {
                return;
            }

            const attachmentCount = await applyTemplateParamsToEmail(subject, body, sendFrom, templateName, selectedTemplateId, templateRecipients);

            await Swal.fire({
                title: 'Template Applied',
                text: attachmentCount > 0
                    ? buildSuccessMessage(attachmentCount)
                    : 'Template applied successfully. No attachments were copied.',
                icon: 'success',
                confirmButtonText: 'OK'
            });
        } catch (e) {
            console.error('Failed to load template - Full error:', e);
            console.error('Response text:', e.responseText);
            console.error('Status:', e.status);
            const message = getAttachmentErrorMessage(e, 'Failed to load template. Please try again.');
            if (e.isTemplateAttachmentValidationError) {
                abp.notify.error(message, null, { life: TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS });
            } else if (e.isTemplateAttachmentError) {
                setTemplateAttachmentError(message);
                abp.notify.error(message, null, { life: TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS });
            } else {
                abp.notify.error(message);
            }
        }
    }


    function handleShowBCC() {
        // Show BCC input row and hide the button
        UIElements.bccInputRow.addClass('show');
        UIElements.btnShowBCC.addClass('hide');
        UIElements.inputEmailBCC.focus();
    }

    function toggleBCCVisibility() {
        const bccValue = UIElements.inputEmailBCC.val().trim();

        if (bccValue) {
            // If BCC has value, show row and hide button
            UIElements.bccInputRow.addClass('show');
            UIElements.btnShowBCC.addClass('hide');
        } else {
            // If BCC is empty, hide row and show button
            UIElements.bccInputRow.removeClass('show');
            UIElements.btnShowBCC.removeClass('hide');
        }
    }

    async function handleNewEmail(fromTemplate = false, templateSubject = '', templateBody = '', templateFrom = '', templateName = '', templateId = '') {
        if (!isApplicantEmail) {
            // Read saved addresses each time; Applicant Info can change without reloading this widget.
            applicationDetails = await loadApplicationDetails();
            const recipients = [applicationDetails.contactEmail, applicationDetails.contact2Email]
                .filter(email => typeof email === 'string' && email.trim())
                .map(email => email.trim());
            defaultValues.emailTo = recipients
                .filter((email, index) => recipients.findIndex(recipient =>
                    recipient.toLowerCase() === email.toLowerCase()) === index)
                .join('; ');
        }

        // Set context flag - if loaded from template, it's not application email context
        isApplicationEmailContext = !fromTemplate;
        if (!fromTemplate) {
            setTemplateAttachmentError(null);
        }

        // Update body class for CSS visibility control
        if (isApplicationEmailContext) {
            document.body.classList.add('application-email-context');
        } else {
            document.body.classList.remove('application-email-context');
        }

        isViewingDraft = true; // New emails are drafts
        draftHasUnsavedChanges = false;
        resetEmailBody();
        const normalizedTemplateName = normalizeTemplateName(templateName);
        const normalizedTemplateId = (templateId || '').toString();
        $('#EmailTemplateName').val(normalizedTemplateName);
        originalTemplateState = { name: normalizedTemplateName, id: normalizedTemplateId };
        activeTemplateId = normalizedTemplateId || null;
        UIElements.inputEmailTo.val(defaultValues.emailTo);
        UIElements.inputOriginalEmailTo.val(defaultValues.emailTo);
        UIElements.inputOriginalEmailCC.val(defaultValues.emailCC);
        UIElements.inputOriginalEmailBCC.val(defaultValues.emailBCC);
        UIElements.inputOriginalEmailFrom.val(defaultValues.emailFrom);
        UIElements.inputOriginalEmailSubject.val(templateSubject);
        UIElements.inputOriginalEmailBody.val(templateBody);

        try {
            const draftId = await initializeDraft(UIElements.applicationId);
            UIElements.inputEmailId.val(draftId);
            isNewEmailDraft = true;
            newDraftId = draftId;
        } catch (e) {
            console.warn('Failed to initialize email draft:', e);
            abp.notify.error('Failed to create email draft. Please try again.');
            return;
        }

        tinymce.get("EmailBody")?.remove();   

        // Show modal FIRST so element is in DOM
        UIElements.inputEmailSubject.val(templateSubject);
        setEmailFromAddress(templateFrom || defaultValues.emailFrom);
        showModalEmail();

        // Then initialize TinyMCE
        tinymce.init({
            license_key: 'gpl',
            selector: '#EmailBody',            
            plugins: getPlugins(),
            menubar: 'file edit view insert format tools',
            toolbar: getToolbarOptions(),
            resize: true,
            statusbar: true,
            elementpath: false,
            branding: false,
            promotion: false,
            content_css: false,
            skin: false,
            ui_container: '.details-scrollable',
            setup: function (editor) {
                // Register Variables menu button - only in TEMPLATE context (not application)
                if (!isApplicationEmailContext) {
                    registerVariablesMenuButton(editor);
                }

                editor.on("input", (e) => {
                    UIElements.inputEmailBody.val(editor.getContent());
                    handleDraftChange();
                });
                editorInstance = editor;
            },
            init_instance_callback: function (editor) {
                try {
                    if (templateBody) {
                        const sanitizedTemplateBody = sanitizeTinyMceHtml(templateBody);
                        editor.setContent(sanitizedTemplateBody, { format: 'html' });
                        UIElements.inputEmailBody.val(sanitizedTemplateBody);
                    } else {
                        editor.setContent('');
                    }
                } catch (e) {
                    console.error('Error setting TinyMCE content:', e);
                }

                // Create label/button container unconditionally
                setTimeout(() => {
                    const $menubar = $(editor.getContainer()).find('.tox-menubar');
                    if (!$menubar.length) return;

                    updateSelectedTemplateLabel(templateName, templateId);

                    // Templates button - add to TinyMCE menu bar at bottom
                    if (!$menubar.find('.templates-button-container').length) {
                        const $templatesSelect = createTemplateSelect(templateName, isViewingDraft);
                        bindTemplateSelectEvents($templatesSelect, isViewingDraft);
                        $menubar.append($templatesSelect);
                    }
                }, 0);  // setTimeout for rendering after editor init
            }
        });

        $('#email-attachments-section').show();
        $('#email_attachment_upload_btn').show();
        initEmailAttachmentsTable(UIElements.inputEmailId.val(), true);
        resetValidationErrors();

        // Return the draft ID so it can be used by the caller (e.g., for copying template attachments)
        return newDraftId;
    }

    function showModalEmail() {
        UIElements.emailForm.addClass('active');
        UIElements.btnNewEmail.addClass('hide');
        UIElements.alertEmailReadonly.addClass('hide');
        UIElements.btnSave.show();
        UIElements.btnSend.show();
        UIElements.btnSendDropdown.show();
        UIElements.btnDiscard.show();
        UIElements.btnSendClose.show();
        if (!capabilities.canSend) {
            UIElements.btnSend.hide();
            UIElements.btnSendDropdown.hide();
        }
        if (isNotificationEmail) {
            UIElements.btnSendClose.hide();
        }
        toggleBCCVisibility();
    }

    function validateEmailTo(suppressToast = false) {
        const result = validateEmailField(UIElements.inputEmailToField, true, !suppressToast);
        return suppressToast ? result : result.isValid; // For backward compatibility
    }

    function validateEmailCC(suppressToast = false) {
        const result = validateEmailField(UIElements.inputEmailCC[0], false, !suppressToast);
        return suppressToast ? result : result.isValid; // For backward compatibility
    }

    function validateEmailBCC(suppressToast = false) {
        const result = validateEmailField(UIElements.inputEmailBCC[0], false, !suppressToast);
        return suppressToast ? result : result.isValid; // For backward compatibility
    }

    function handleConfirmSendEmail() {
        UIElements.confirmationModal.hide();
        UIElements.emailSpinner.show();
        const templateName =
            normalizeTemplateName($('#EmailTemplateName').val()) ||
            normalizeTemplateName($("#EmailTemplate option:selected").text());

        const rawDateTime = UIElements.inputSendOnDateTime.length ? UIElements.inputSendOnDateTime.val() : '';
        // Hidden field already holds the UTC ISO string set when the modal was confirmed.
        const sendOnDateTime = rawDateTime || null;

        // Ensure body content is synced from editor
        let emailBody = '';
        if (editorInstance) {
            emailBody = editorInstance.getContent();
        } else if (tinymce.get('EmailBody')) {
            emailBody = tinymce.get('EmailBody').getContent();
        } else {
            emailBody = UIElements.inputEmailBody.val();
        }

        performSendEmail(emailBody, templateName, sendOnDateTime);
    }

    function performSendEmail(emailBody, templateName, sendOnDateTime) {
        $.ajax({
            url: '/api/app/email/send',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify({
                emailId: UIElements.inputEmailId[0].value,
                applicationId: UIElements.applicationId,
                applicantId: isApplicantEmail ? applicantId : null,
                templateId: activeTemplateId || null,
                emailTo: UIElements.inputEmailTo[0].value,
                emailCC: UIElements.inputEmailCC[0].value,
                emailBCC: UIElements.inputEmailBCC[0].value,
                emailFrom: UIElements.inputEmailFrom[0].value,
                emailBody: emailBody,
                emailSubject: UIElements.inputEmailSubject[0].value,
                currentUserId: decodeURIComponent(abp.currentUser.id),
                emailTemplateName: templateName,
                sendOnDateTime: sendOnDateTime,
            })
        }).done(function () {
            isNewEmailDraft = false; newDraftId = null;
            hideConfirmation();
            handleCloseEmail();
            const isNotificationEmail = $('#NotificationEmailContext').val() === 'true';
            abp.notify.success(isNotificationEmail ? 'Your email has been sent.' : 'Your email is being sent');
            // Pass along which application this save/send actually belonged to — a listener elsewhere on the
            // page (e.g. a multi-application context switching selection) can't otherwise tell which row this
            // completion is for, since UIElements.applicationId isn't visible outside this closure.
            PubSub.publish(refreshTopic, { applicationId: UIElements.applicationId, applicantId: isApplicantEmail ? applicantId : null });
            if (isNotificationEmail) {
                PubSub.publish('notification_email_sent');
            }
        }).fail(function (error) {
            hideConfirmation();
            abp.notify.error(getAttachmentErrorMessage(
                error,
                'An error occurred and your email could not be sent.'));
        });
    }

    function hideConfirmation() {
        UIElements.confirmationModal.hide();
        UIElements.emailSpinner.hide();
        $('#modal-content, #modal-background').removeClass('active');
    }

    function showConfirmation() {
        UIElements.confirmationModal.show();
        $('#modal-content, #modal-background').addClass('active');
    }

    function handleSaveEmail(e) {
        if (validateEmailForm(e)) {
            // Check if email is scheduled
            const sendOnDateTime = UIElements.inputSendOnDateTime.val();
            if (sendOnDateTime) {
                // Email is scheduled, show confirmation
                Swal.fire({
                    title: 'Scheduled Email',
                    text: 'Scheduled Emails can not be saved as Draft',
                    icon: 'info',
                    confirmButtonText: 'OK'
                });
                UIElements.btnSave.prop('disabled', false);
                return;
            }

            const templateName =
                normalizeTemplateName($('#EmailTemplateName').val()) ||
                normalizeTemplateName($("#EmailTemplate option:selected").text());

            UIElements.btnSave.prop('disabled', true);

            // Ensure body content is synced from editor
            let emailBody = '';
            if (editorInstance) {
                emailBody = editorInstance.getContent();
            } else if (tinymce.get('EmailBody')) {
                emailBody = tinymce.get('EmailBody').getContent();
            } else {
                emailBody = UIElements.inputEmailBody.val();
            }

            $.ajax({
                url: '/api/app/email/save-draft',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({
                    emailId: UIElements.inputEmailId[0].value,
                    applicationId: UIElements.applicationId,
                    applicantId: isApplicantEmail ? applicantId : null,
                    templateId: activeTemplateId || null,
                    emailTo: UIElements.inputEmailTo[0].value,
                    emailCC: UIElements.inputEmailCC[0].value,
                    emailBCC: UIElements.inputEmailBCC[0].value,
                    emailFrom: UIElements.inputEmailFrom[0].value,
                    emailBody: emailBody,
                    emailSubject: UIElements.inputEmailSubject[0].value,
                    currentUserId: decodeURIComponent(abp.currentUser.id),
                    emailTemplateName: templateName,
                    sendOnDateTime: UIElements.inputSendOnDateTime.val() || null,
                })
            }).done(function () {
                isNewEmailDraft = false; newDraftId = null;
                handleCloseEmail();
                abp.notify.success('Your email has been saved.');
                // See the matching comment in performSendEmail's success handler above.
                PubSub.publish(refreshTopic, { applicationId: UIElements.applicationId, applicantId: isApplicantEmail ? applicantId : null });
                if ($('#NotificationEmailContext').val() === 'true') {
                    PubSub.publish('notification_email_saved');
                }
            }).fail(function () {
                UIElements.btnSave.prop('disabled', false);
                abp.notify.error('An error ocurred your email could not be saved.');
            });
        } else {
            // validateEmailForm() already shows the error toast if there are validation errors
            return false;
        }
    }

    function validateEmailField(fieldElement, isRequired = false, showToast = true, onlyShowErrorsIfHasContent = false) {
        // Get the field's value and trim whitespace
        let emailValue = fieldElement.value.trim();

        // Remove trailing commas, semicolons, or spaces
        let endIndex = emailValue.length;
        while (endIndex > 0) {
            const trailingCharacter = emailValue[endIndex - 1];
            if (trailingCharacter !== ';' && trailingCharacter !== ',' && trailingCharacter.trim() !== '') {
                break;
            }
            endIndex--;
        }
        emailValue = emailValue.slice(0, endIndex);

        // If the field is empty and not required, clear any existing errors
        if (!isRequired && emailValue === '') {
            return clearFieldErrors(fieldElement);
        }

        // Split by comma or semicolon, and trim each email
        let emails = emailValue.split(/[,;]/g).map(email => email.trim());
        let fieldName = fieldElement.name;
        let errorSpan = getOrCreateErrorSpan(fieldElement, fieldName);

        // Validate each email
        const validationResult = validateEmailsInField(emails, emailValue, fieldName, errorSpan, fieldElement, isRequired, showToast);
        return validationResult;
    }

    globalThis.validateEmailField = validateEmailField;

    function clearFieldErrors(fieldElement) {
        let errorSpan = $(`span[data-valmsg-for*='${fieldElement.name}']`)[0];
        if (errorSpan) {
            $(errorSpan).addClass('field-validation-valid').removeClass('field-validation-error');
            $(errorSpan).html('');
        }
        $(fieldElement).removeClass('input-validation-error');
        return { isValid: true, error: null };
    }

    function getOrCreateErrorSpan(fieldElement, fieldName) {
        let errorSpan = $(`span[data-valmsg-for*='${fieldName}']`)[0];

        if (!errorSpan) {
            errorSpan = document.createElement('span');
            errorSpan.className = 'field-validation-valid';
            errorSpan.dataset.valmsgFor = fieldName;
            errorSpan.dataset.valmsgReplace = 'true';
            fieldElement.parentNode.appendChild(errorSpan);
        }
        return errorSpan;
    }

    function validateEmailsInField(emails, emailValue, fieldName, errorSpan, fieldElement, isRequired, showToast) {
        for (let emailStr of emails) {
            // Skip empty emails in optional fields
            if (emailStr === '' && !isRequired) continue;

            // Get error message for this email
            const errorMessage = getEmailValidationError(emailStr, emailValue, fieldName);
            if (errorMessage) {
                updateErrorSpanDisplay(errorSpan, fieldElement, errorMessage, showToast);
                return { isValid: false, error: errorMessage };
            }
        }

        // All emails valid - clear errors
        $(errorSpan).addClass('field-validation-valid').removeClass('field-validation-error');
        $(errorSpan).html('');
        $(fieldElement).removeClass('input-validation-error');
        return { isValid: true, error: null };
    }

    function updateErrorSpanDisplay(errorSpan, fieldElement, errorMessage, showToast) {
        $(errorSpan).addClass('field-validation-error').removeClass('field-validation-valid');
        $(errorSpan).html(errorMessage);
        $(fieldElement).addClass('input-validation-error');
        if (showToast) {
            showValidationErrorToast([errorMessage]);
        }
    }


    function getTinyMceContent() {
        let tinymceContent = '';
        if (editorInstance) {
            tinymceContent = editorInstance.getContent({ format: 'text' }).trim();
        } else {
            tinymceContent = tinymce.get('EmailBody')?.getContent({ format: 'text' }).trim() || UIElements.inputEmailBody.val().trim();
        }
        return tinymceContent;
    }


    function handleEmailFormValidationResult(isValid, allErrors, errorList, fieldName, onlyErrorIsTinyMCE) {
        if (onlyErrorIsTinyMCE) {
            let fieldElement = $('textarea[name="' + fieldName + '"]');
            fieldElement.removeClass('input-validation-error');
            fieldElement.siblings('.field-validation-error').remove();
            if (allErrors.length > 0) {
                showValidationErrorToast(allErrors);
                return false;
            }
            return true;
        }

        if (isValid && allErrors.length === 0) return true;

        // Collect jQuery validator errors
        const formErrors = errorList.map(err => {
            if (err.element?.name === 'EmailFrom' && /^This field is required\.?$/i.test(err.message)) {
                return 'The From field is required.';
            }
            return normalizeErrorMessage(err.message);
        });
        formErrors.forEach(err => {
            if (!allErrors.includes(err)) allErrors.push(err);
        });

        if (allErrors.length > 0) {
            showValidationErrorToast(allErrors);
        }
        return false;
    }

    function validateEmailForm(e) {
        // Prevent form submission and stop propagation
        e.stopPropagation();
        e.preventDefault();

        // Sync TinyMCE content to textarea BEFORE running jQuery validation
        if (editorInstance) {
            UIElements.inputEmailBody.val(editorInstance.getContent());
        } else {
            UIElements.inputEmailBody.val(tinymce.get('EmailBody')?.getContent() || UIElements.inputEmailBody.val());
        }

        // Run jQuery validation for other required fields (Subject, Body, From)
        let isValid = UIElements.emailForm.valid();
        let validator = UIElements.emailForm.validate();
        let fieldName = 'EmailBody';
        let errorList = validator.errorList;

        // Run custom email validations after jQuery validation so jQuery does not clear custom field errors.
        let toResult = validateEmailTo(true); // suppressToast = true
        let ccResult = validateEmailCC(true);
        let bccResult = validateEmailBCC(true);
        let allErrors = collectEmailFieldErrors(toResult, ccResult, bccResult);

        console.log('Email field validation results:', { toResult, ccResult, bccResult });
        console.log('Collected email errors:', allErrors);

        // Get TinyMCE content and check validation state
        let tinymceContent = getTinyMceContent();
        let onlyErrorIsTinyMCE = checkOnlyErrorIsTinyMCE(isValid, errorList, fieldName, tinymceContent);

        // Handle validation result using helper
        return handleEmailFormValidationResult(isValid, allErrors, errorList, fieldName, onlyErrorIsTinyMCE);
    }

    function handleSendEmail(e) {
        if (templateAttachmentError) {
            e?.preventDefault();
            abp.notify.error(templateAttachmentError, null, { life: TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS });
            return false;
        }

        // Check if the form is valid
        if (validateEmailForm(e)) {
            showConfirmation(); // Show confirmation if the form is valid
            return true; // Return true to indicate success
        }
        // validateEmailForm() already shows the error toast if there are validation errors
        return false;
    }

    function handleDraftChange() {
        if (isDiscardingDraft) {
            return;
        }
        // Only allow draft changes if we're viewing a draft email
        if (!isViewingDraft) {
            console.log('handleDraftChange: Returning early because isViewingDraft is false');
            return;
        }
        console.log('handleDraftChange: Processing for draft email');
        const isDraftChanged = checkDraftChanges();
        UIElements.btnSave.prop('disabled', !isDraftChanged);
        UIElements.btnDiscard.prop('disabled', !isDraftChanged);
        setDraftHasUnsavedChanges(isDraftChanged);
    }

    function setDraftHasUnsavedChanges(hasChanges) {
        draftHasUnsavedChanges = hasChanges;
        if (typeof FormTracker !== 'undefined') {
            FormTracker.refresh();
        }
    }

    // Text fields only fire 'change' on blur, so also compare them live to catch an edit still being typed.
    function hasPendingDraftFieldEdits() {
        return UIElements.inputEmailTo.val() !== UIElements.inputOriginalEmailTo.val() ||
            UIElements.inputEmailCC.val() !== UIElements.inputOriginalEmailCC.val() ||
            UIElements.inputEmailBCC.val() !== UIElements.inputOriginalEmailBCC.val() ||
            UIElements.inputEmailSubject.val() !== UIElements.inputOriginalEmailSubject.val();
    }

    function registerWithFormTracker() {
        if (typeof FormTracker === 'undefined') {
            return;
        }

        FormTracker.register('email-draft', {
            element: UIElements.emailForm,
            label: l('FormTracker:Section.EmailDraft'),
            isDirty: () => UIElements.emailForm.hasClass('active') &&
                isViewingDraft &&
                !isDiscardingDraft &&
                (draftHasUnsavedChanges || hasPendingDraftFieldEdits() || (isNewEmailDraft && Boolean(activeTemplateId)))
        });
    }

    function checkDraftChanges() {
        const currentTemplateName = normalizeTemplateName($('#EmailTemplateName').val());
        const originalTemplateName = normalizeTemplateName(originalTemplateState.name);

        return UIElements.inputEmailTo.val() !== UIElements.inputOriginalEmailTo.val() ||
            UIElements.inputEmailCC.val() !== UIElements.inputOriginalEmailCC.val() ||
            UIElements.inputEmailBCC.val() !== UIElements.inputOriginalEmailBCC.val() ||
            UIElements.inputEmailFrom.val() !== UIElements.inputOriginalEmailFrom.val() ||
            UIElements.inputEmailSubject.val() !== UIElements.inputOriginalEmailSubject.val() ||
            UIElements.inputEmailBody.val() !== UIElements.inputOriginalEmailBody.val() ||
            currentTemplateName !== originalTemplateName;
    }

    function resetValidationErrors() {
        UIElements.emailForm.find('.field-validation-error').each(function () {
            $(this).removeClass('field-validation-error').addClass('field-validation-valid').html('');
        });
    }


    $('#EmailTemplate').on('change', async function () {
        console.log(this.value);

        try {
            resetValidationErrors();
            let templateDetails = await loadTemplateDetails(this.value);
            if (isApplicantEmail) {
                await applyTemplateToEmail(templateDetails);
                return;
            }
            const templateData = extractTemplateData(applicationDetails, mappingConfig);
            const template = Handlebars.compile(templateDetails.bodyHTML);

            // Render the compiled template with data
            const renderedHtml = template(templateData);
            $('#EmailFrom').val(templateDetails.sendFrom)
            $('#EmailSubject').val(templateDetails.subject)
            if (renderedHtml) {
                editorInstance.setContent(renderedHtml);
            }

            // Only enable save button if we're viewing a draft
            if (isViewingDraft) {
                UIElements.btnSave.attr('disabled', false);
            }
        } catch (error) {
            console.error("Error loading data:", error);
        }
    });
    function getTemplateVariables() {
        return new Promise((resolve, reject) => {
            $.ajax({
                url: `/api/app/template/template-variables?templateType=${templateType}`,
                type: 'GET',
                success: function (response) {
                    resolve(response);
                },
                error: function (xhr, status, error) {
                    reject(error);
                }
            });
        });
    }

    function loadTemplateDetails(templateId) {
        if (isApplicantEmail) {
            return fetchTemplateById(templateId);
        }
        return new Promise((resolve, reject) => {
            $.ajax({
                url: `/api/app/template/${templateId}/template-by-id`,
                type: 'GET',
                success: function (response) {
                    resolve(response);
                },
                error: function (xhr, status, error) {
                    reject(error);
                }
            });
        });
    }

    function loadApplicationDetails() {
        return new Promise((resolve, reject) => {
            $.ajax({
                url: `/api/app/grant-application/${UIElements.applicationId}`,
                type: 'GET',
                success: function (response) {
                    resolve(response);
                },
                error: function (xhr, status, error) {
                    reject(error);
                }
            });
        });
    }


    const currencyFormatter = createCurrencyFormatter();

    function processString(token, inputString) {
        const formatters = {
            currency: ['approved_amount', 'recommended_amount', 'requested_amount'],
            date: ['submission_date', 'approval_date', 'project_start_date', 'project_end_date'],
            lookup: ['category', 'status', 'decline_rationale']
        };

        // Handle currency formatting first
        if (formatters.currency.includes(token)) {
            if (inputString === null || inputString === undefined || inputString === '') {
                return '';
            }

            const numericValue = Number(inputString);
            return Number.isFinite(numericValue) ? currencyFormatter.format(numericValue) : '<ERROR: Invalid Amount>';
        }

        // Return non-string values as-is
        if (typeof inputString !== 'string') {
            return inputString ?? '';
        }

        // Handle date formatting
        if (formatters.date.includes(token)) {
            const dateTime = luxon.DateTime.fromISO(inputString);
            return dateTime.isValid
                ? dateTime.setLocale(abp.localization.currentCulture.name).toUTC().toLocaleString()
                : '';
        }

        // Handle lookup fields to Title Case
        if (formatters.lookup.includes(token)) {
            return toTitleCase(inputString.replaceAll('_', ' '));
        }

        return inputString;
    }

    const buildTodayDateSpan = () => new Handlebars.SafeString(buildTodayDateHtml());

    const buildTodayDateHtml = () => {
        const formatted = new Intl.DateTimeFormat('en-CA', {
            timeZone: 'Etc/GMT+7',
            year: 'numeric',
            month: 'long',
            day: 'numeric'
        }).format(new Date());
        return `<span data-token="today_date">${formatted}</span>`;
    };

    const refreshTodayDateSpans = (html) => {
        if (!html) return html;
        return html.replaceAll(
            /<span\s[^>]*?data-token="today_date"[^>]*?>[\s\S]*?<\/span>/gi,
            buildTodayDateHtml()
        );
    };

    function registerVariablesMenuButton(editor) {
        editor.ui.registry.addMenuButton('variablesButton', {
            text: 'Variables',
            fetch: (callback) => {
                callback(buildVariablesMenuItems(mappingConfig, editor));
            }
        });
    }

    function extractTemplateData(apiResponse, mappingConfig) {
        const templateData = {};

        mappingConfig.forEach(mapping => {
            const { token } = mapping;
            let { mapTo } = mapping;
            if (token === 'contact2_full_name' && (mapTo === 'contact2FullName' || mapTo === 'signingAuthorityFullName')) {
                mapTo = 'contact2Name';
            }

            if (!mapTo) {
                templateData[token] = token === 'today_date' ? buildTodayDateSpan() : "";
                return;
            }

            const value = getValueByPath(apiResponse, mapTo);

            let formatValue = processString(token, value);
            templateData[token] = formatValue ?? "";
        });

        return templateData;
    }

    function buildConfirmationMessage() {
        let message = 'Selecting a template will revert any changes made to this email.';
        if (activeTemplateAttachmentCount > 0) {
            const count = activeTemplateAttachmentCount;
            const plural = count === 1 ? '' : 's';
            message += `\n\nThe ${count} attachment${plural} from the previous template will be removed and replaced with any new template attachments.`;
        }
        return message;
    }

    async function showTemplateConfirmation() {
        const result = await Swal.fire({
            title: 'Apply Template?',
            text: buildConfirmationMessage(),
            icon: 'warning',
            showCancelButton: true,
            confirmButtonText: 'Apply Template',
            cancelButtonText: 'Cancel'
        });
        return result.isConfirmed;
    }

    async function populateEmailFields(fields, body, templateRecipients) {
        UIElements.inputEmailSubject.val(fields.subject);
        if (body) {
            editorInstance.setContent(body);
        }
        UIElements.inputEmailBody.val(body || '');
        setEmailFromAddress(fields.sendFrom || defaultValues.emailFrom);
        if (isApplicantEmail || templateRecipients) {
            UIElements.inputEmailTo.val(templateRecipients).trigger('change');
        }
    }

    // Helper function to apply a template to the current email
    async function applyTemplateToEmail(template) {
        try {
            const currentEmailId = UIElements.inputEmailId.val();
            if (isApplicantEmail) {
                template = await fetchTemplateById(template.id || template.Id);
            }
            const fields = extractTemplateFields(template);

            await validateTemplateAttachments(fields.id);

            if (!await showTemplateConfirmation()) {
                return;
            }

            let body = fields.body;
            body = await processTemplateBody(body);

            const templateRecipients = await resolveTemplateRecipientEmailsFromApi(template, fields.id);
            const attachmentCount = await copyTemplateAttachments(fields.id, currentEmailId);
            await populateEmailFields(fields, body, templateRecipients);

            activeTemplateId = fields.id;
            activeTemplateAttachmentCount = attachmentCount;
            setTemplateAttachmentError(null);
            updateSelectedTemplateLabel(fields.name, fields.id);
            handleDraftChange();

            if (emailAttachmentsTable) {
                emailAttachmentsTable.ajax.reload();
            }

            const message = buildSuccessMessage(attachmentCount);
            await showSuccessNotification(message);
        } catch (e) {
            console.error('Failed to apply template:', e);
            const message = getAttachmentErrorMessage(e, 'Failed to apply template. Please try again.');
            if (e.isTemplateAttachmentValidationError) {
                abp.notify.error(message, null, { life: TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS });
            } else if (e.isTemplateAttachmentError) {
                setTemplateAttachmentError(message);
                abp.notify.error(message, null, { life: TEMPLATE_ATTACHMENT_ERROR_TOAST_LIFE_MS });
            } else {
                abp.notify.error(message);
            }
        }
    }

    let isViewingDraft = false; // Track if we're viewing a draft email

    async function preloadTemplates() {
        if (cachedTemplates) return;
        try {
            cachedTemplates = await $.ajax({
                url: `/api/form-notifications/templates?templateType=${templateType}`,
                type: 'GET'
            });
        } catch (e) {
            console.warn('Failed to preload templates:', e);
            cachedTemplates = [];
        }
    }

    function createTemplateSelect(selectedRecordTemplateName, isDraft) {
        const $templatesSelect = $('<select>')
            .addClass('templates-select templates-button-container')
            .attr('title', 'Select a template to apply');

        $templatesSelect.prop('disabled', !isDraft);

        $('<option>')
            .val('')
            .text(selectedRecordTemplateName || 'Templates')
            .prop('selected', true)
            .prop('disabled', true)
            .prop('hidden', !selectedRecordTemplateName)
            .appendTo($templatesSelect);

        if (cachedTemplates?.length > 0) {
            populateTemplatesSelectOptions($templatesSelect, cachedTemplates);
        }

        return $templatesSelect;
    }

    function bindTemplateSelectEvents($select, isDraft) {
        $select.on('change', async function () {
            if (!isDraft) return;
            const $this = $(this);
            const selectedTemplateId = $this.val();
            if (!selectedTemplateId) return;
            
            $this.val('');
            
            const template = await fetchTemplateById(selectedTemplateId);
            if (!template) {
                abp.notify.error('Template not found.');
                return;
            }
            
            await applyTemplateToEmail(template);
        });

        $select.on('click', async function (e) {
            if (!isDraft || $(this).prop('disabled')) {
                e.preventDefault();
                return;
            }
            
            try {
                await ensureTemplatesSelectOptionsLoaded($(this));
            } catch (err) {
                console.error('Failed to load templates:', err);
                abp.notify.error('Failed to load templates.');
            }
        });
    }

    function getSelectedEmailPermissions(data) {
        const status = (data?.status || '').toString().trim().toLowerCase();
        const isDraftRecord = status === 'draft';
        // Drafts reopened from history are saved drafts; changing them needs Edit even for their creator.
        const canEditDraft = isDraftRecord && capabilities.canEdit;

        return {
            canEditDraft,
            isDraft: isDraftRecord && (canEditDraft || capabilities.canSend)
        };
    }

    function abandonNewDraftOnSelection() {
        if (!isNewEmailDraft || !newDraftId) {
            return;
        }

        $.ajax({ url: `/api/app/email-notification/${newDraftId}/email`, type: 'DELETE' })
            .catch(e => console.warn('Failed to delete abandoned draft on email_selected:', e));
        isNewEmailDraft = false;
        newDraftId = null;
    }

    function populateSelectedEmailFields(data, displayBody) {
        $('#EmailTemplateName').val(resolveEmailRecordTemplateName(data));
        UIElements.inputEmailId.val(data.id);
        UIElements.inputOriginalEmailTo.val(data.toAddress);
        UIElements.inputOriginalEmailCC.val(data.cc?.replaceAll(',', '; ') ?? '');
        UIElements.inputOriginalEmailBCC.val(data.bcc?.replaceAll(',', '; ') ?? '');
        UIElements.inputOriginalEmailFrom.val(data.fromAddress);
        UIElements.inputOriginalEmailSubject.val(data.subject);
        UIElements.inputEmailTo.val(data.toAddress);
        UIElements.inputEmailCC.val(data.cc?.replaceAll(',', '; ') ?? '');
        UIElements.inputEmailBCC.val(data.bcc?.replaceAll(',', '; ') ?? '');
        setEmailFromAddress(data.fromAddress);
        UIElements.inputEmailSubject.val(data.subject);
        UIElements.inputEmailBody.val(displayBody);
        UIElements.inputOriginalEmailBody.val(displayBody);
    }

    function populateSelectedEmailSchedule(data) {
        UIElements.inputSendOnDateTime.val(data.sendOnDateTime || '');
        updateScheduledDateDisplay();
    }

    function initializeSelectedEmailEditor(displayBody, selectedRecordTemplateName, canEditDraft) {
        resetEmailBody();
        editorInstance = null;
        tinymce.get("EmailBody")?.remove();

        tinymce.init({
            license_key: 'gpl',
            selector: '#EmailBody',
            plugins: getPlugins(),
            menubar: 'file edit view insert format tools',
            toolbar: getToolbarOptions(),
            resize: true,
            statusbar: true,
            elementpath: false,
            branding: false,
            promotion: false,
            content_css: false,
            skin: false,
            ui_container: '.details-scrollable',
            setup: function (editor) {
                editor.on("input", () => {
                    UIElements.inputEmailBody.val(editor.getContent());
                    handleDraftChange();
                });
                editorInstance = editor;
            },
            init_instance_callback: function (editor) {
                const bodyContent = displayBody || '';
                const sanitizedBodyContent = bodyContent ? sanitizeTinyMceHtml(bodyContent) : '';
                editor.setContent(sanitizedBodyContent);
                UIElements.inputEmailBody.val(sanitizedBodyContent);

                setTimeout(() => {
                    const $menubar = $(editor.getContainer()).find('.tox-menubar');
                    if (!$menubar.length) return;

                    updateSelectedTemplateLabel(selectedRecordTemplateName, activeTemplateId || '');
                    if (!$menubar.find('.templates-button-container').length) {
                        const $templatesSelect = createTemplateSelect(selectedRecordTemplateName, canEditDraft);
                        bindTemplateSelectEvents($templatesSelect, canEditDraft);
                        $menubar.append($templatesSelect);
                    }
                    updateSelectedTemplateLabel(selectedRecordTemplateName, activeTemplateId || '');
                }, 100);
            }
        });
    }

    function setSelectedEmailTemplate(data) {
        if (!data.templateName) {
            return;
        }

        const option = $('#EmailTemplate').find('option').filter(function () {
            return $(this).text() === data.templateName;
        });
        if (option.length > 0) {
            $('#EmailTemplate').val(option.val());
        }
    }

    function configureSelectedEmailActions(isDraft, canEditDraft) {
        $('#templateListContainer').show();
        $('#EmailTemplate').prop('disabled', !canEditDraft);

        if (canEditDraft) {
            enableEmail();
            handleDraftChange();
            $('#email_attachment_upload_btn').show();
            return;
        }

        disableEmail();
        $('#email_attachment_upload_btn').hide();
        if (!isDraft) {
            UIElements.btnClearSchedule.hide();
            setTimeout(() => {
                if (!isViewingDraft) {
                    UIElements.btnSave.prop('disabled', true);
                    UIElements.btnSend.prop('disabled', true);
                    UIElements.btnSendDropdown.prop('disabled', true);
                    UIElements.btnDiscard.prop('disabled', true);
                }
            }, 100);
            return;
        }

        UIElements.btnSend.prop('disabled', !!templateAttachmentError);
        UIElements.btnSendDropdown.prop('disabled', !!templateAttachmentError);
    }

    // This widget is the sole subscriber to each of these four topics anywhere in the app (confirmed by
    // project-wide search) — unsubscribe before re-subscribing so repeated initializeEmailsWidget() calls
    // don't leave stale handlers (bound to a previous, now-discarded DOM/closure) stacking up alongside the
    // current one.
    registerWithFormTracker();

    PubSub.unsubscribe(selectedTopic);
    PubSub.unsubscribe('applicant_info_updated');
    PubSub.unsubscribe(deletedTopic);
    PubSub.unsubscribe('reload_email_attachments_table');

    PubSub.subscribe(selectedTopic, (msg, data) => {
        console.log("EMAIL SELECTED EVENT FIRED", data);
        templateAttachmentError = null;
        isApplicationEmailContext = true;
        document.body.classList.add('application-email-context');

        const { canEditDraft, isDraft } = getSelectedEmailPermissions(data);
        isViewingDraft = isDraft;
        draftHasUnsavedChanges = false;
        console.log('isViewingDraft set to:', isViewingDraft);
        selectedEmailData = structuredClone(data);

        abandonNewDraftOnSelection();

        const selectedRecordTemplateName = resolveEmailRecordTemplateName(data);
        activeTemplateId = data?.templateId || data?.emailTemplateId || data?.TemplateId || data?.EmailTemplateId || null;
        originalTemplateState = {
            name: selectedRecordTemplateName,
            id: (activeTemplateId || '').toString()
        };

        // Only drafts pick up the current date. Sent and scheduled emails must show the
        // "Today's Date" value that was frozen into the body when they left the draft state.
        // Note:
        // Only drafts that can be edited pick up the current date. Sent and scheduled emails must show the
        // "Today's Date" value that was frozen into the body when they left the draft state.
        const displayBody = canEditDraft && !isApplicantEmail ? refreshTodayDateSpans(data.body) : data.body;

        resetValidationErrors();
        initializeSelectedEmailEditor(displayBody, selectedRecordTemplateName, canEditDraft);
        populateSelectedEmailFields(data, displayBody);
        populateSelectedEmailSchedule(data);
        setSelectedEmailTemplate(data);
        configureSelectedEmailActions(isDraft, canEditDraft);
        $('#email-attachments-section').show();
        initEmailAttachmentsTable(data.id, canEditDraft, isDraft);

        console.log("About to call showModalEmail() - emailForm element:", UIElements.emailForm);
        showModalEmail();
        if (!canEditDraft) {
            UIElements.btnSave.hide();
        }
        console.log("showModalEmail() called successfully");
        resetValidationErrors();
    });

    PubSub.subscribe(
        'applicant_info_updated',
        (_, ApplicantInfoObj) => {
            if (!isApplicantEmail && ApplicantInfoObj + "" !== "undefined"
                && ApplicantInfoObj.ContactEmail + "" != "undefined"
                && ApplicantInfoObj.ContactEmail !== "") {
                UIElements.inputEmailTo[0].value = ApplicantInfoObj.ContactEmail;
            }
        }
    );

    PubSub.subscribe(deletedTopic, (msg, data) => {
        if (UIElements.inputEmailId.val() === data.id) {
            isNewEmailDraft = false; newDraftId = null;
            closeEmailFormUI();
        }
    });

    PubSub.subscribe('reload_email_attachments_table', () => {
        reloadEmailAttachmentsTable();
    });

    // canEditAttachments controls the remove buttons; validateTotalSize gates Send on the size limit and
    // must stay on for send-only users, who can send a draft without being able to edit it.
    function initEmailAttachmentsTable(emailLogId, canEditAttachments, validateTotalSize = canEditAttachments) {
        if (emailAttachmentsTable) {
            emailAttachmentsTable.destroy();
            emailAttachmentsTable = null;
        }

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
                    unity.notifications.emails.emailLogAttachment.getListByEmailLogId,
                    function () { return emailLogId; },
                    function (result) { return { data: result }; }
                ),
                columnDefs: [
                    {
                        title: '<i class="fa-solid fa-paperclip"></i>',
                        width: '40px',
                        className: 'text-center',
                        orderable: false,
                        render: function () {
                            return '<i class="fa-solid fa-paperclip"></i>';
                        }
                    },
                    {
                        title: 'Document Name',
                        data: 'fileName',
                        className: 'data-table-header text-break',
                        width: '40%'
                    },
                    {
                        title: 'Date',
                        data: 'time',
                        className: 'data-table-header',
                        width: '130px',
                        render: function (data, type) {
                            if (type === 'display' || type === 'filter') {
                                return new Date(data).toDateString();
                            }
                            return data;
                        }
                    },
                    {
                        title: 'Attached by',
                        data: 'attachedBy',
                        className: 'data-table-header',
                        width: '25%'
                    },
                    {
                        title: 'File Size',
                        data: 'fileSize',
                        className: 'data-table-header',
                        width: '90px',
                        render: function (data) {
                            if (!data) return '—';
                            const mb = data * 0.000001;
                            return mb >= 1 ? mb.toFixed(2) + ' MB' : (data / 1024).toFixed(0) + ' KB';
                        }
                    },
                    {
                        title: '',
                        data: 'id',
                        width: '80px',
                        className: 'text-center',
                        orderable: false,
                        render: function (data) {
                            return canEditAttachments ? generateEmailAttachmentButtonContent(data) : '';
                        }
                    }
                ],
                drawCallback: function () {
                    if (validateTotalSize) {
                        checkTotalAttachmentSize();
                    }
                }
            })
        );
    }

    function checkTotalAttachmentSize() {
        const totalMaxFileSize = Number.parseFloat(
            decodeURIComponent($('#TotalEmailAttachmentMaxFileSize').val()) || '25'
        );

        let totalBytes = 0;
        if (emailAttachmentsTable) {
            emailAttachmentsTable.rows().data().each(function (row) {
                totalBytes += (row.fileSize || 0);
            });
        }

        const totalMB = totalBytes * 0.000001;
        const isExceeded = totalMB > totalMaxFileSize;

        if (isExceeded) {
            $('#email-attachment-size-error-message').text(
                'The total size of all attachments (' + totalMB.toFixed(2) + ' MB) exceeds the ' +
                'maximum allowed ' + totalMaxFileSize + ' MB. Please remove one or more attachments before sending.'
            );
            $('#email-attachment-size-error').show();
            $('#btn-send-top').prop('disabled', true);
        } else {
            $('#email-attachment-size-error').hide();
            $('#btn-send-top').prop('disabled', !!templateAttachmentError);
        }
    }

    function reloadEmailAttachmentsTable() {
        if (emailAttachmentsTable) {
            emailAttachmentsTable.ajax.reload();
        }
    }

    $('#email_attachment_upload_btn').on('click', function () {
        $('#email_attachment_upload').click();
    });

    $('#email_attachment_upload').on('change', function () {
        uploadEmailFiles('email_attachment_upload');
    });

    function uploadEmailFiles(inputId) {
        const emailLogId = $('#EmailId').val();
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
            url: `/api/app/attachment/email/${emailLogId}/upload`,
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
}

$(document).ready(function () {
    // This script is now also bundled on pages (e.g. GrantApplications' list page) that mount this widget's
    // markup dynamically, later, only for users with the right permission/feature — never as part of the
    // page's own initial HTML. Only auto-run setup if the widget's markup (and the ambient hidden fields it
    // reads, like #DetailsViewApplicationId) is actually already present, as it always is on the page that
    // server-renders this widget directly (GrantApplications/Details). Callers that mount this widget
    // dynamically elsewhere call window.EmailsWidget.reinitialize() themselves once their markup exists.
    if ($('#EmailForm').length) {
        initializeEmailsWidget();
    }
});

// Exposed so callers that dynamically (re)mount this widget's markup elsewhere on the page — outside the
// normal single server-rendered-once-per-page usage on GrantApplications/Details — can re-run its setup
// against the freshly-inserted DOM. See SendEmailNotificationModal.js for the current caller.
window.EmailsWidget = window.EmailsWidget || {};
window.EmailsWidget.reinitialize = initializeEmailsWidget;


/**
 * Returns TinyMCE editor toolbar options
 * @returns {string} Toolbar configuration
 */
function getToolbarOptions() {
    return 'undo redo | styles | bold italic | alignleft aligncenter alignright alignjustify | bullist numlist | link image | code preview';
}

/**
 * Returns TinyMCE editor plugins
 * @returns {string} Comma-separated plugin names
 */
function getPlugins() {
    return 'lists link image preview code';
}

/**
 * Returns a valid template name, or empty when placeholder/sentinel values are selected.
 * @param {string} value - Candidate template name
 * @returns {string} Normalized template name
 */
function normalizeTemplateName(value) {
    const name = (value || '').trim();
    if (!name) {
        return '';
    }

    const lowerName = name.toLowerCase();
    if (
        lowerName === 'please select' ||
        lowerName === 'select a template' ||
        lowerName === 'templates' ||
        lowerName === 'no template selected' ||
        lowerName.includes('select')
    ) {
        return '';
    }

    return name;
}

function resolveEmailRecordTemplateName(emailRecord) {
    const rawName = [
        emailRecord?.templateName,
        emailRecord?.emailTemplateName,
        emailRecord?.template,
        emailRecord?.templateTitle,
        emailRecord?.TemplateName,
        emailRecord?.EmailTemplateName,
        emailRecord?.Template,
        emailRecord?.TemplateTitle
    ].find(value => normalizeTemplateName(value));

    return normalizeTemplateName(rawName || '');
}

/**
 * TinyMCE can throw when loading persisted blob: URIs without a matching blob cache entry.
 * Strip blob URL values without interpreting the content as DOM HTML. This is not a
 * general-purpose HTML security sanitizer.
 * @param {string} html - Raw HTML
 * @returns {string} HTML with persisted blob URL values removed
 */
function sanitizeTinyMceHtml(html) {
    if (!html || typeof html !== 'string') {
        return html || '';
    }

    return html.replace(/blob:[^"'()\s<>]+/gi, '');
}


/**
 * Displays validation error toast using abp.notify
 * @param {string[]} errors - Array of error messages to display
 */
function showValidationErrorToast(errors) {
    if (!errors?.length) return;

    // Build error message with line breaks for each error
    let errorMessage = errors.map((err, idx) => (idx === 0 ? '• ' : '') + err).join('<br>• ');

    console.log('Showing validation errors:', errors);

    const errorTitle = 'Validation Error' + (errors.length > 1 ? 's' : '');
    abp.notify.error(errorMessage, errorTitle);
}

/**
 * Gets email validation error message
 * @param {string} emailStr - Email string to validate
 * @param {string} emailValue - Email value for error context
 * @param {string} fieldName - Field name for error message
 * @returns {string|null} Error message or null if valid
 */
function getEmailValidationError(emailStr, emailValue, fieldName) {
    if (emailStr === '' || !validateEmail(emailStr)) {
        let errorMessage;
        if (emailStr === '') {
            errorMessage = emailValue.length > 0
                ? `An email is required after each comma or semicolon.`
                : `The ${escapeHtml(fieldName)} field is required.`;
        } else {
            errorMessage = `Please enter a valid email in ${escapeHtml(fieldName)}: ${escapeHtml(emailStr)}`;
        }
        return normalizeErrorMessage(errorMessage);
    }
    return null;
}

/**
 * Deletes email attachment with confirmation
 * @param {string} attachmentId - Attachment ID to delete
 */
function deleteEmailAttachment(attachmentId) {
    abp.message.confirm(
        'Are you sure you want to delete this attachment?',
        'Delete Attachment',
        function (confirmed) {
            if (confirmed) {
                unity.notifications.emails.emailLogAttachment
                    .delete(attachmentId)
                    .then(function () {
                        abp.notify.success('Attachment deleted successfully.');
                        PubSub.publish('reload_email_attachments_table');
                    })
                    .catch(function (e) {
                        console.warn('Failed to delete attachment:', e);
                        abp.notify.error('Failed to delete attachment.');
                    });
            }
        }
    );
}


/**
 * Generates HTML for email attachment button
 * @param {string} attachmentId - Attachment ID
 * @returns {string} HTML for attachment button
 */
function generateEmailAttachmentButtonContent(attachmentId) {
    return `<button class="btn fullWidth" style="margin:10px" type="button" onclick="deleteEmailAttachment('${attachmentId}')">
                <i class="fa-solid fa-xmark"></i>
            </button>`;
}

/**
 * Collects email field validation errors
 * @param {object} toResult - To field validation result
 * @param {object} ccResult - CC field validation result
 * @param {object} bccResult - BCC field validation result
 * @returns {string[]} Array of error messages
 */
function collectEmailFieldErrors(toResult, ccResult, bccResult) {
    let allErrors = [];
    if (!toResult.isValid && toResult.error) allErrors.push(toResult.error);
    if (!ccResult.isValid && ccResult.error) allErrors.push(ccResult.error);
    if (!bccResult.isValid && bccResult.error) allErrors.push(bccResult.error);
    return allErrors;
}

/**
 * Checks if only TinyMCE editor has validation error
 * @param {boolean} isValid - Overall form validity
 * @param {array} errorList - jQuery validator error list
 * @param {string} fieldName - Field name to check
 * @param {string} tinymceContent - TinyMCE editor content
 * @returns {boolean} True if only TinyMCE has error
 */
function checkOnlyErrorIsTinyMCE(isValid, errorList, fieldName, tinymceContent) {
    return !isValid && errorList.length === 1 &&
        errorList[0].element.name === fieldName &&
        tinymceContent.length > 0;
}


function validateEmailFieldWithOptions(fieldElement, isRequired = false, showToast = false, onlyShowErrorsIfHasContent = false) {
    const result = globalThis.validateEmailField(fieldElement, isRequired, showToast, onlyShowErrorsIfHasContent);
    return result;
}

/**
 * Trims input value on keyup event
 * @param {event} e - Keyup event
 */
function handleKeyUpTrim(e) {
    let trimmedString = e.currentTarget.value.trim();
    e.currentTarget.value = trimmedString;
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

/**
 * Escapes HTML special characters to prevent XSS
 * @param {string} str - String to escape
 * @returns {string} HTML-escaped string
 */
function escapeHtml(str) {
    return String(str)
        .replaceAll('&', '&amp;')
        .replaceAll('<', '&lt;')
        .replaceAll('>', '&gt;')
        .replaceAll('"', '&quot;')
        .replaceAll("'", '&#39;');
}

/**
 * Normalizes error messages by replacing field names with user-friendly labels
 * @param {string} message - Error message to normalize
 * @returns {string} Normalized error message
 */
function normalizeErrorMessage(message) {
    if (!message) return message;

    // Handle "The {FieldName} field" format
    message = message
        .replaceAll(/The EmailTo field/gi, 'The To field')
        .replaceAll(/The EmailCC field/gi, 'The CC field')
        .replaceAll(/The EmailBCC field/gi, 'The BCC field')
        .replaceAll(/The EmailFrom field/gi, 'The From field')
        .replaceAll(/The EmailSubject field/gi, 'The Subject field')
        .replaceAll(/The EmailBody field/gi, 'The Body field');

    // Also handle just the field names themselves in case they appear elsewhere
    message = message.replaceAll(/(EmailTo|EmailCC|EmailBCC|EmailFrom|EmailSubject|EmailBody)/g, (match) => {
        const replacements = {
            'EmailTo': 'To',
            'EmailCC': 'CC',
            'EmailBCC': 'BCC',
            'EmailFrom': 'From',
            'EmailSubject': 'Subject',
            'EmailBody': 'Body'
        };
        return replacements[match] ?? match;
    });

    return message;
}


function buildVariablesMenuItems(config, editor) {
    return (config || [])
        .filter(item => item.token !== 'contact_full_name' && item.token !== 'contact2_full_name')
        .map(item => ({
            type: 'menuitem',
            text: item.name,
            onAction: () => {
                editor.insertContent(`{{${item.token}}}`);
            }
        }));
}

/**
 * Validates date values
 * @param {number} month - Month (1-12)
 * @param {number} day - Day (1-31)
 * @param {number} year - Year
 * @returns {boolean} True if valid date
 */
function isValidDate(month, day, year) {
    const date = new Date(year, month - 1, day);
    return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day;
}

/**
 * Converts string to title case
 * @param {string} str - String to convert
 * @returns {string} Title-cased string
 */
function toTitleCase(str) {
    return str.toLowerCase().replaceAll(/\b\w/g, function (char) {
        return char.toUpperCase();
    });
}

/**
 * Gets nested object property by dot-notation path
 * @param {object} obj - Object to traverse
 * @param {string} path - Property path (e.g., "applicant.applicantName")
 * @returns {*} Value at path or undefined
 */
function getValueByPath(obj, path) {
    return path.split('.').reduce((acc, key) => acc?.[key], obj);
}

/**
 * Creates a currency formatter for Canadian dollars
 * @returns {Intl.NumberFormat} Formatter instance
 */
function createCurrencyFormatter() {
    return new Intl.NumberFormat('en-CA', {
        style: 'currency',
        currency: 'CAD',
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    });
}

function extractTemplateFields(template) {
    return {
        subject: template.subject || template.Subject || '',
        body: template.body || template.bodyHTML || template.Body || template.BodyHTML || '',
        sendFrom: template.sendFrom || template.SendFrom || '',
        id: template.id || template.Id,
        name: template.name || template.Name || 'Unnamed Template'
    };
}

function findTemplateById(templates, templateId) {
    let selectedTemplate = templates.find(t => t.id === templateId);
    let useUpperCase = false;

    if (!selectedTemplate) {
        console.warn('Template not found with camelCase, checking with PascalCase...');
        console.log('Available template IDs:', templates.map(t => t.id || t.Id));
        selectedTemplate = templates.find(t => t.Id === templateId);
        useUpperCase = true;
    }

    return { selectedTemplate, useUpperCase };
}

function extractTemplateValues(template, useUpperCase) {
    const subject = useUpperCase ? template.Subject : template.subject;
    const body = useUpperCase ? (template.Body || template.BodyHTML) : (template.body || template.bodyHTML);
    const sendFrom = useUpperCase ? template.SendFrom : template.sendFrom;
    const name = useUpperCase ? template.Name : template.name;
    return { subject, body, sendFrom, name };
}

function buildSuccessMessage(attachmentCount) {
    const plural = attachmentCount === 1 ? '' : 's';
    const verbForm = attachmentCount === 1 ? 'has' : 'have';
    return attachmentCount > 0
        ? `${attachmentCount} attachment${plural} from the template ${verbForm} been copied to this email.`
        : 'Template applied successfully. No attachments were copied.';
}

async function showSuccessNotification(message) {
    await Swal.fire({
        title: 'Template Applied',
        text: message,
        icon: 'success',
        confirmButtonText: 'OK'
    });
}
