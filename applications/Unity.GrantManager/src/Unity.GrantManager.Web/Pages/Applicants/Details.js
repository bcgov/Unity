$(document).ready(function () {
    // Initialize page
    initializeApplicantDetailsPage();
    initializeUnsavedChangesGuard();
    scheduleInitialLayoutPasses();

    globalThis.addEventListener('applicant-submissions-layout-changed', function () {
        applyTabHeightOffset();
        debouncedResizeAwareDataTables();
        scheduleDeferredLayoutPass();
    });
    globalThis.addEventListener('applicant-contacts-layout-changed', function () {
        applyTabHeightOffset();
        debouncedResizeAwareDataTables();
        scheduleDeferredLayoutPass();
    });
    globalThis.addEventListener('applicant-addresses-layout-changed', function () {
        applyTabHeightOffset();
        debouncedResizeAwareDataTables();
        scheduleDeferredLayoutPass();
    });

    // Handle breadcrumb back button
    $('#goBackToApplicants').on('click', function () {
        void FormTracker.navigate('/GrantApplicants');
    });

    // Handle tab switching animations
    $('button[data-bs-toggle="tab"]').on('shown.bs.tab', function (e) {
        let targetTab = $(e.target).attr('data-bs-target');
        const targetEl = targetTab ? document.querySelector(targetTab) : null;
        if (targetEl) $(targetEl).addClass('fade-in-load visible');
        if ($(e.target).closest('#detailsTab').length) {
            syncLeftTabScrollPosition(targetTab);
            scheduleLeftTabScrollReset(targetTab);
        }
        applyTabHeightOffset();
        scheduleDeferredLayoutPass();
    });

    TabUtils.initialize({
        entityType: 'applicant',
        entityId: $('#DetailsViewApplicantId').val(),
        groups: [
            {
                id: 'left',
                tabListSelector: '#detailsTab > .nav-tabs',
                contentSelector: '#detailsTabContent'
            },
            {
                id: 'right',
                tabListSelector: '#main-right .details-nav',
                contentSelector: '#myTabContent'
            }
        ]
    });

    // Add event listeners for tab clicks to adjust DataTables
    $('#detailsTab > .nav-tabs > li').on('click', function () {
        debouncedAdjustTables('detailsTab');
        scheduleDeferredLayoutPass();
    });

    $('#myTabContent li').on('click', function () {
        debouncedAdjustTables('myTabContent');
    });

    // Handle resizable divider
    initializeResizableDivider();
    initCommentsWidget();
    if ($('#applicantEmailsWidget').length) {
        const emailsWidgetManager = new abp.WidgetManager({
            wrapper: '#applicantEmailsWidget',
            filterCallback: function () {
                return {
                    applicantId: $('#DetailsViewApplicantId').val(),
                    applicationId: '00000000-0000-0000-0000-000000000000',
                    currentUserId: $('#CurrentUserId').val()
                };
            }
        });
        PubSub.subscribe('ApplicantEmail_refresh', () => emailsWidgetManager.refresh());
    }
    initializeStatusActions();
});

const LEFT_INTERNAL_SCROLL_TABS = new Set(['nav-submissions']);
const INITIAL_LAYOUT_DELAYS = [0, 120, 300, 650, 1100];
const DEFERRED_LAYOUT_DELAYS = [0, 30, 120, 250];
const LEFT_TAB_SCROLL_RESET_DELAYS = [0, 40, 120, 220];

function initializeApplicantDetailsPage() {
    // Hide loading spinner and show content
    setTimeout(function () {
        $('#main-loading').fadeOut(300, function () {
            $('.fade-in-load').addClass('visible');
            applyTabHeightOffset();
        });
    }, 500);

    // Initialize tooltips if any
    let tooltipTriggerList = Array.prototype.slice.call(document.querySelectorAll('[data-bs-toggle="tooltip"]'));
    tooltipTriggerList.forEach(function (tooltipTriggerEl) {
        bootstrap.Tooltip.getOrCreateInstance(tooltipTriggerEl);
    });
}

// Widgets on this page register their unsaved state with FormTracker; this turns on the leave-page warning.
function initializeUnsavedChangesGuard() {
    const l = abp.localization.getResource('GrantManager');
    FormTracker.initialize({
        guardNavigation: true,
        tabIndicators: true,
        text: {
            title: l('FormTracker:UnsavedChangesTitle'),
            message: l('FormTracker:UnsavedChangesMessage'),
            sectionsHeading: l('FormTracker:UnsavedSectionsHeading'),
            confirm: l('FormTracker:LeaveWithoutSaving'),
            cancel: l('FormTracker:ContinueEditing'),
            tabIndicator: l('FormTracker:TabHasUnsavedChanges')
        }
    });
}

// Debounce utility function
function debounce(func, wait) {
    let timeout;
    return function (...args) {
        clearTimeout(timeout);
        timeout = setTimeout(() => func.apply(this, args), wait);
    };
}

// Debounced DataTable resizing function (called during panel resize)
const debouncedResizeAwareDataTables = debounce(() => {
    $('table[data-resize-aware="true"]:visible').each(function () {
        try {
            const table = $(this).DataTable();
            table.columns.adjust();
        }
        catch (error) {
            console.error('Failed to adjust DataTable columns:', error);
        }
    });
}, 15);

// Debounced function for adjusting tables in specific container when tab is clicked
const debouncedAdjustTables = debounce(adjustVisibleTablesInContainer, 15);

function adjustVisibleTablesInContainer(containerId) {
    const activeTab = $(`#${containerId} div.active`);
    const tables = activeTab.find('table[data-resize-aware="true"]:visible');

    tables.each(function () {
        try {
            const table = $(this).DataTable();
            table.columns.adjust();
        }
        catch (error) {
            console.error('Failed to adjust DataTable in tab:', error);
        }
    });
}

function applyTabHeightOffset() {
    applyMainContainerHeight();
    applyLeftPanelLayout();
    resizeSubmissionsScrollBody();
    applyRightPanelLayout();
}

function syncLeftTabScrollPosition(targetTabSelector) {
    const leftTabContent = document.querySelector('#detailsTab .tab-content');
    if (!leftTabContent) {
        return;
    }

    leftTabContent.scrollTop = 0;

    const targetPane = targetTabSelector ? document.querySelector(targetTabSelector) : null;
    if (targetPane) {
        targetPane.scrollTop = 0;
    }
}

function scheduleLeftTabScrollReset(targetTabSelector) {
    LEFT_TAB_SCROLL_RESET_DELAYS.forEach((delay) => {
        setTimeout(() => {
            const leftTabContent = document.querySelector('#detailsTab .tab-content');
            if (leftTabContent) {
                leftTabContent.scrollTop = 0;
            }

            const targetPane = targetTabSelector ? document.querySelector(targetTabSelector) : null;
            if (targetPane) {
                targetPane.scrollTop = 0;
                targetPane.querySelectorAll('div, section, form').forEach((element) => {
                    if (element.scrollTop > 0) {
                        element.scrollTop = 0;
                    }
                });
            }
        }, delay);
    });
}

function scheduleInitialLayoutPasses() {
    scheduleLayoutPasses(INITIAL_LAYOUT_DELAYS);
}

function scheduleDeferredLayoutPass() {
    scheduleLayoutPasses(DEFERRED_LAYOUT_DELAYS);
}

function resizeSubmissionsScrollBody() {
    const submissionsTable = document.getElementById('ApplicantSubmissionsTable');
    const tabContent = document.querySelector('#detailsTab .tab-content');
    const submissionsTableWrapper = document.getElementById(
        'ApplicantSubmissionsTable_wrapper'
    );
    const submissionsScrollBody = submissionsTableWrapper?.querySelector(
        '.dt-scroll-body'
    );

    if (submissionsTable && $.fn.DataTable?.isDataTable(submissionsTable)) {
        const submissionsDataTable = $(submissionsTable).DataTable();
        const scrollResize = submissionsDataTable?.settings?.()[0]?._scrollResize;

        if (scrollResize && typeof scrollResize._size === 'function') {
            scrollResize._size();
            return;
        }
    }

    if (!tabContent || !submissionsTableWrapper || !submissionsScrollBody) {
        return;
    }

    const tabContentRect = tabContent.getBoundingClientRect();
    const wrapperRect = submissionsTableWrapper.getBoundingClientRect();
    const availableWrapperHeight = Math.floor(tabContentRect.bottom - wrapperRect.top - 8);

    if (availableWrapperHeight <= 0) {
        return;
    }

    let reservedHeight = 0;
    Array.from(submissionsTableWrapper.children).forEach((child) => {
        const childRect = child.getBoundingClientRect();

        if (child.contains(submissionsScrollBody)) {
            const bodyRect = submissionsScrollBody.getBoundingClientRect();
            reservedHeight += Math.max(0, Math.ceil(childRect.height - bodyRect.height));
            return;
        }

        reservedHeight += Math.ceil(childRect.height);
    });

    const maxBodyHeight = Math.max(140, availableWrapperHeight - reservedHeight - 4);
    submissionsScrollBody.style.maxHeight = `${maxBodyHeight}px`;
    submissionsScrollBody.style.overflowY = 'auto';
    submissionsScrollBody.style.overflowX = 'auto';
}


function scheduleLayoutPasses(delays) {
    delays.forEach((delay) => {
        setTimeout(() => {
            applyTabHeightOffset();
            debouncedResizeAwareDataTables();
        }, delay);
    });
}

function applyMainContainerHeight() {
    const mainContainer = document.getElementById('main-container');
    if (!mainContainer) {
        return;
    }

    const availableMainHeight = getAvailableViewportHeight(mainContainer, 360);
    mainContainer.style.height = `${availableMainHeight}px`;
    mainContainer.style.overflow = 'hidden';
}

function applyLeftPanelLayout() {
    const detailsTab = document.getElementById('detailsTab');
    const tabContent = detailsTab?.querySelector('.tab-content');
    if (!tabContent) {
        return;
    }

    const availableLeftHeight = getAvailableViewportHeight(tabContent, 220);
    tabContent.style.height = `${availableLeftHeight}px`;

    const activeLeftPane = tabContent.querySelector('.tab-pane.active');
    const activeLeftPaneId = activeLeftPane?.id;
    const usesInternalScroll = LEFT_INTERNAL_SCROLL_TABS.has(activeLeftPaneId);

    tabContent.style.overflowY = usesInternalScroll ? 'hidden' : 'auto';
    if (usesInternalScroll) {
        tabContent.scrollTop = 0;
    }

}

function applyRightPanelLayout() {
    const rightTabContent = document.getElementById('myTabContent');
    if (!rightTabContent) {
        return;
    }

    const availableRightHeight = getAvailableViewportHeight(rightTabContent, 220);
    rightTabContent.style.height = `${availableRightHeight}px`;
    rightTabContent.style.overflowY = 'auto';
}

function getAvailableViewportHeight(element, minHeight) {
    const bottomSpacing = 12;
    return Math.max(
        minHeight,
        Math.floor(globalThis.innerHeight - element.getBoundingClientRect().top - bottomSpacing)
    );
}

function initializeResizableDivider() {
    const divider = document.getElementById('main-divider');
    const leftPanel = document.getElementById('main-left');
    const rightPanel = document.getElementById('main-right');
    const container = document.getElementById('main-container');
    const storageKey = 'applicantDetailsLeftWidth';
    const minPercentage = 20;
    const maxPercentage = 80;

    if (!divider || !leftPanel || !rightPanel || !container) return;

    let isResizing = false;

    const handleMouseMove = (e) => {
        if (!isResizing) return;

        const containerRect = container.getBoundingClientRect();
        const mouseX = e.clientX;
        const containerLeft = containerRect.left;
        const containerWidth = containerRect.width;

        // Calculate percentage
        const leftPercentage = ((mouseX - containerLeft) / containerWidth) * 100;
        const rightPercentage = 100 - leftPercentage;

        // Set minimum and maximum widths
        if (leftPercentage >= minPercentage && leftPercentage <= maxPercentage) {
            leftPanel.style.width = leftPercentage + '%';
            rightPanel.style.width = rightPercentage + '%';

            // Resize DataTables during panel resize
            debouncedResizeAwareDataTables();
            applyTabHeightOffset();
            localStorage.setItem(storageKey, leftPercentage.toString());
        }
    };

    const handleMouseUp = () => {
        isResizing = false;
        document.removeEventListener('mousemove', handleMouseMove);
        document.removeEventListener('mouseup', handleMouseUp);

        // Remove visual feedback
        document.body.style.cursor = '';
    };

    const restoreDividerPosition = () => {
        const savedPercentage = Number.parseFloat(localStorage.getItem(storageKey));
        if (Number.isNaN(savedPercentage)) {
            return;
        }

        const clampedPercentage = Math.min(Math.max(savedPercentage, minPercentage), maxPercentage);
        leftPanel.style.width = clampedPercentage + '%';
        rightPanel.style.width = (100 - clampedPercentage) + '%';
    };

    restoreDividerPosition();

    divider.addEventListener('mousedown', function () {
        isResizing = true;
        document.addEventListener('mousemove', handleMouseMove);
        document.addEventListener('mouseup', handleMouseUp);

        // Add visual feedback
        document.body.style.cursor = 'col-resize';
    });

    globalThis.addEventListener('resize', restoreDividerPosition);
    globalThis.addEventListener('resize', applyTabHeightOffset);
}

function initCommentsWidget() {
    const currentUserId = decodeURIComponent($('#CurrentUserId').val());
    const applicantCommentsWidgetManager = new abp.WidgetManager({
        wrapper: '#applicantCommentsWidget',
        filterCallback: function () {
            return {
                ownerId: $('#DetailsViewApplicantId').val(),
                commentType: 2, // Unity.GrantManager.Comments.CommentType.ApplicantComment
                currentUserId: currentUserId,
            };
        },
    });

    updateCommentsCounters();
    PubSub.subscribe('ApplicantComment_refresh', () => {
        applicantCommentsWidgetManager.refresh();
        updateCommentsCounters();
    });
}

function updateCommentsCounters() {
    setTimeout(() => {
        $('.comments-container')
            .map(function () {
                $('#' + $(this).data('counttag')).text($(this).data('count'));
            })
            .get();
    }, 500);
}

function uploadApplicantFiles(inputId) {
    let applicantId = decodeURIComponent($('#DetailsViewApplicantId').val());
    let currentUserId = decodeURIComponent($('#CurrentUserId').val());
    let currentUserName = decodeURIComponent($('#CurrentUserName').val());
    let url =
        '/api/app/attachment/applicant/' +
        applicantId +
        '/upload?userId=' +
        currentUserId +
        '&userName=' +
        currentUserName;
    uploadFiles(inputId, url, 'refresh_applicant_attachment_list');
}

function uploadFiles(inputId, urlStr, channel) {
    let input = document.getElementById(inputId);
    let files = input.files;
    let formData = new FormData();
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
    const maxFileSize = decodeURIComponent($('#MaxFileSize').val());

    let isAllowedTypeError = false;
    let isMaxFileSizeError = false;
    if (files.length == 0) {
        return;
    }

    for (let file of files) {
        if (
            !allowedTypes.includes(
                file.name
                    .slice(file.name.lastIndexOf('.') + 1, file.name.length)
                    .toLowerCase()
            )
        ) {
            isAllowedTypeError = true;
        }
        if (file.size * 0.000001 > maxFileSize) {
            isMaxFileSizeError = true;
        }

        formData.append('files', file);
    }

    if (isAllowedTypeError) {
        input.value = null;
        return abp.notify.error('Error', 'File type not supported');
    }
    if (isMaxFileSizeError) {
        input.value = null;
        return abp.notify.error(
            'Error',
            'File size exceeds ' + maxFileSize + 'MB'
        );
    }

    $.ajax({
        url: urlStr,
        data: formData,
        processData: false,
        contentType: false,
        type: 'POST',
        success: function (data) {
            abp.notify.success(data.responseText, 'File Upload Is Successful');
            PubSub.publish(channel);
            input.value = null;
        },
        error: function (data) {
            abp.notify.error(data.responseText, 'File Upload Not Successful');
            PubSub.publish(channel);
            input.value = null;
        },
    });
}

PubSub.subscribe('update_applicant_attachment_count', function (msg, data) {
    $('#applicant_attachment_count').text(data.files);
});

function initializeStatusActions() {
    const applicantId = decodeURIComponent($('#DetailsViewApplicantId').val());

    $(document).on('click', '.applicant-status-action', function () {
        const $btn = $(this);
        const newStatus = $btn.data('status');

        abp.message.confirm(
            `Set applicant status to "${newStatus}"?`,
            'Confirm Status Change',
            function (confirmed) {
                if (!confirmed) return;

                $('#ApplicantStatusDropdown .dropdown-toggle').buttonBusy();

                unity.grantManager.applicants.applicant
                    .updateApplicantStatus(applicantId, newStatus)
                    .then(function () {
                        const $badge = $('.applicant-details-breadcrumb .applicant-status');
                        if ($badge.length) {
                            $badge.text(newStatus).show();
                        } else {
                            $('.applicant-details-breadcrumb').append(
                                $('<div class="applicant-status"></div>').text(newStatus)
                            );
                        }

                        $('#ApplicantStatusActiveButton').prop('disabled', newStatus === 'Active');
                        $('#ApplicantStatusInactiveButton').prop('disabled', newStatus === 'Inactive');
                        $('#ApplicantCurrentStatus').val(newStatus);

                        abp.notify.success(`Applicant status set to ${newStatus}.`, 'Status Updated');
                    })
                    .catch(function (err) {
                        abp.notify.error(abp.localization.localize('Error', 'AbpUi'));
                        console.warn('Status update failed:', err);
                    })
                    .always(function () {
                        $('#ApplicantStatusDropdown .dropdown-toggle').buttonBusy(false);
                    });
            }
        );
    });
}
