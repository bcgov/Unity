// Fetch raw markdown for comment editing
async function fetchRawCommentMarkdown(commentId, ownerId, commentType) {
    try {
        const result = await unity.grantManager.comments.comment.get(commentId, {
            ownerId: ownerId,
            commentType: commentType
        });
        return result.comment;
    } catch (error) {
        console.error('Error fetching raw comment:', error);
        return null;
    }
}

$(function () {
    const l = abp.localization.getResource('GrantManager');
    const assigneeListElement = document.getElementById("assigneeListData");
    const assigneeList = JSON.parse(assigneeListElement.dataset.assignees);
    const mentionDataList = assigneeList.map(item => ({
        key: item.FullName,
        value: item.FullName,
        email: item.Email,
    }));
    const formTrackerOwnerIds = new Set();

    initTribute(mentionDataList);

    // Selectors are re-resolved on each check, so registrations survive the widget refreshing its markup.
    function registerCommentsWithFormTracker(ownerId) {
        if (!ownerId || formTrackerOwnerIds.has(ownerId) || typeof FormTracker === 'undefined') {
            return;
        }

        formTrackerOwnerIds.add(ownerId);
        const addCommentSelector = '#' + CSS.escape('addCommentTextArea' + ownerId);
        const commentsSelector = '#' + CSS.escape('comments-div-' + ownerId);
        FormTracker.register('comments:' + ownerId, {
            element: addCommentSelector,
            label: l('FormTracker:Section.Comments'),
            isDirty: () => hasUnsavedComment(addCommentSelector, commentsSelector)
        });
    }

    function hasUnsavedComment(addCommentSelector, commentsSelector) {
        if (($(addCommentSelector).val() || '').trim() !== '') {
            return true;
        }

        return $(commentsSelector).find('.comment-input-multiple').toArray().some((textarea) => {
            const editMode = textarea.closest('.edit-mode');
            if (!editMode || editMode.style.display === 'none') {
                return false;
            }

            const original = $(textarea).data('formtrackerOriginal') ?? '';
            return textarea.value !== original;
        });
    }

    $('.comment-input').each(function () {
        registerCommentsWithFormTracker($(this).data('ownerid'));
    });

    $('body').on('focusin', '.comment-input, .comment-input-multiple', function () {
        const ownerId = $(this).data('ownerid') || $(this).closest('.comments-container').data('ownerid');
        registerCommentsWithFormTracker(ownerId);
    });

    $('body').on('click', '.edit-button', async function (e) {
        e.preventDefault();
        let itemId = $(this).data('id');
        let ownerId = $(this).data('ownerid');
        let commentType = $(this).data('type');
        
        // Fetch raw markdown from API for editing
        const rawMarkdown = await fetchRawCommentMarkdown(itemId, ownerId, commentType);
        if (rawMarkdown !== null) {
            $(".comment-input-multiple[data-id='" + itemId + "']").val(rawMarkdown);
        }
        toggleEditMode(itemId);
        const $editInput = $(".comment-input-multiple[data-id='" + itemId + "']");
        $editInput.data('formtrackerOriginal', $editInput.val());
        registerCommentsWithFormTracker(ownerId);
    });

    $('body').on('focus', '.comment-input', function () {     
        $('#addCommentContainer' + $(this).data('ownerid')).css('display', 'flex');
    });

    $('body').on('click', '.edit-comment-cancel-button', function () {        
        let itemId = $(this).data('id');                        
        toggleEditMode(itemId);
        $(".comment-input-multiple[data-id='" + itemId + "']").val($(".comment-lbl[data-id='" + itemId + "']").text());
        refreshCommentsFormTracker();
    });

    $('body').on('click', '.edit-comment-save-button', function () {
        const isEdit = true;
        let itemId = $(this).data('id');
        const tempOwnerId = $(this).data('ownerid');
        const tempType = $(this).data('type');
        let editedValue = $(".comment-input-multiple[data-id='" + itemId + "']").val();
        const mentions = findTaggedMentions(editedValue, mentionDataList);

        if (mentions.length > 0) {
            const mentionedNamesEmail = mentions.map(m => m.email);
            sendComment(isEdit, tempOwnerId, tempType, editedValue, mentionedNamesEmail, itemId, mentionDataList);
        } else {
            updateComment(tempOwnerId, itemId, editedValue, tempType, mentionDataList);
        }
    });

    $('body').on('click', '.add-comment-save-button', function () {
        const isEdit = false;
        const tempOwnerId = $(this).data('ownerid');
        const tempType = $(this).data('type');
        const tempComment = $('#addCommentTextArea' + tempOwnerId).val();
        const mentions = findTaggedMentions(tempComment, mentionDataList);

        if (mentions.length > 0) {
            const mentionedNamesEmail = mentions.map(m => m.email);
            sendComment(isEdit, tempOwnerId, tempType, tempComment, mentionedNamesEmail, null, mentionDataList)
        } else {
            saveComment(tempOwnerId, tempComment, tempType, mentionDataList);
        }
    });

    $('body').on('click', '.add-comment-cancel-button', function () {
        let text = $('#addCommentTextArea' + $(this).data('ownerid')).val();
        if (text.length === 0) {
            $('#addCommentContainer' + $(this).data('ownerid')).css('display', 'none');
        }
        $('#addCommentTextArea' + $(this).data('ownerid')).val('');
        refreshCommentsFormTracker();
    });

    $('body').on('click', '.delete-button', function (e) {
        e.preventDefault();
        let itemId = $(this).data('id');
        let ownerId = $(this).data('ownerid');
        let commentType = $(this).data('type');

        deleteComment(itemId, ownerId, commentType);
    });

    $('body').on('click', '.pin-button', function (e) {
        e.preventDefault();
        let itemId = $(this).data('id');
        let ownerId = $(this).data('ownerid');
        let commentType = $(this).data('type');

        pinComment(itemId, ownerId, commentType, mentionDataList);
    });

    $('body').on('click', '.unpin-button', function (e) {
        e.preventDefault();
        let itemId = $(this).data('id');
        let ownerId = $(this).data('ownerid');
        let commentType = $(this).data('type');

        unpinComment(itemId, ownerId, commentType, mentionDataList);
    });
});


// Only names tagged with "@" (as inserted by the Tribute picker) count as mentions;
// a staff member's name typed as plain text must not trigger a notification email.
function findTaggedMentions(comment, mentionList) {
    if (!comment) {
        return [];
    }
    return mentionList.filter(person => comment.includes(`@${person.value}`));
}

function toggleEditMode(itemId) {
    $(".edit-mode[data-id='" + itemId + "']").toggle();
    let editedValue = $(".comment-input-multiple[data-id='" + itemId + "']").val();
    $(".comment-input-multiple[data-id='" + itemId + "']").val(editedValue.trim());
    $(".read-mode[data-id='" + itemId + "']").toggle();
}

function refreshCommentsFormTracker() {
    if (typeof FormTracker !== 'undefined') {
        FormTracker.refresh();
    }
}

function updateComment(ownerId, commentId, comment, commentType, mentionList) {
    if (comment.length < 1) return;
    try {
        unity.grantManager.comments.comment
            .update({ ownerId: ownerId, commentId: commentId, comment: comment, commentType: commentType })
            .done(function () {
                abp.notify.success(
                    'The comment has been updated.'
                );
                toggleEditMode(commentId);
                $(".comment-lbl[data-id='" + commentId + "']").text(comment);
                refreshCommentsFormTracker();
                PubSub.publish(commentType + '_refresh');
                setTimeout(() => {
                    initTribute(mentionList);
                }, 500);
            });
    }
    catch (error) {
        console.log(error);
    }
}

function saveComment(ownerId, comment, commentType, mentionList) {
    if (comment.length < 1) return;
    try {
        unity.grantManager.comments.comment
            .create({ ownerId: ownerId, comment: comment, commentType: commentType })
            .then((response) => {
                return response;
            })
            .done(function () {
                abp.notify.success(
                    'The comment has been created.'
                );
                // The refreshed widget renders an empty box; clear it now so the comment no longer counts as unsaved.
                $('#addCommentTextArea' + ownerId).val('');
                refreshCommentsFormTracker();
                PubSub.publish(commentType + '_refresh');
                setTimeout(() => {
                    initTribute(mentionList);
                }, 500);
            });
    }
    catch (error) {
        console.log(error);
    }
}

function sendComment(tempIsEdit, tempOwnerId, tempCommentType, tempComment, tempMentionedNamesEmail, tempItemId, mentionList) {
    const submissionNo = $(".reference-no").first().text().trim();
    const applicantName = $(".applicant-name").first().text().trim();
    const subject = submissionNo ? `${submissionNo}-${applicantName}` : applicantName;

    const requestData = {
        subject: subject,
        body: tempComment,
        ownerId: tempOwnerId,
        commentType: tempCommentType,
        mentionNamesEmail: tempMentionedNamesEmail
    };

    return $.ajax({
        url: `/api/app/email-notification/send-comment-notification`,
        type: "POST",
        contentType: "application/json",
        data: JSON.stringify(requestData),
    }).then(response => {
        if (tempIsEdit) {
            updateComment(tempOwnerId, tempItemId, tempComment, tempCommentType, mentionList);
        } else {
            saveComment(tempOwnerId, tempComment, tempCommentType, mentionList);
        }
    }).catch(error => {
        console.error('There was a problem with the post operation:', error);
    });
}

function initTribute(mentionData) {
    //Tributejs getting textarea dynamic id
    const areaWithMentions = document.querySelectorAll('.comment-with-mention');

    let tribute = new Tribute({
        values: mentionData,
        selectTemplate: function (item) {
            if (item === undefined) return null;
            if (this.range.isContentEditable(this.current.element)) {
                return (`<span contenteditable="false"><a class="name-highlighted" href="#" onclick="return false;">${item.original.value}</a><span>`);
            }
            return `@${item.original.value}`;
        },
        requireLeadingSpace: false,
    })

    areaWithMentions.forEach(item => {
        tribute.attach(document.getElementById(item.id));
    });
}

function deleteComment(commentId, ownerId, commentType) {
    abp.message.confirm(
        'Are you sure you want to delete this comment?',
        'Delete Comment',
        function (confirmed) {
            if (confirmed) {
                unity.grantManager.comments.comment.delete(commentId, {
                    ownerId: ownerId,
                    commentType: commentType
                }).then(function () {
                    abp.notify.success('Comment deleted successfully');
                    PubSub.publish(commentType + '_refresh');
                }).catch(function (error) {
                    const message = error?.error?.message || 'Failed to delete comment';
                    abp.notify.error(message);
                    console.error(error);
                });
            }
        }
    );
}

function pinComment(commentId, ownerId, commentType, mentionList) {
    abp.message.confirm(
        'Are you sure you want to pin this comment?',
        'Pin Comment',
        function (confirmed) {
            if (confirmed) {
                unity.grantManager.comments.comment.pin(commentId, {
                    ownerId: ownerId,
                    commentType: commentType
                }).then(function () {
                    abp.notify.success('Comment pinned successfully');

                    PubSub.publish(commentType + '_refresh');
                    setTimeout(() => {
                        initTribute(mentionList);
                    }, 500);
                }).catch(function (error) {
                    abp.notify.error('Failed to pin comment');
                    console.error(error);
                });
            }
        }
    );
}

function unpinComment(commentId, ownerId, commentType, mentionList) {
    unity.grantManager.comments.comment.unpin(commentId, {
        ownerId: ownerId,
        commentType: commentType
    }).then(function () {
        abp.notify.success('Comment unpinned successfully');

        PubSub.publish(commentType + '_refresh');
        setTimeout(() => {
            initTribute(mentionList);
        }, 500);
    }).catch(function (error) {
        abp.notify.error('Failed to unpin comment');
        console.error(error);
    });
}
