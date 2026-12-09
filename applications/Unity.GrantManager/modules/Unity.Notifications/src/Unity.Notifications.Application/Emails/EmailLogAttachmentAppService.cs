using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Notifications.EmailNotifications;
using Unity.Notifications.Permissions;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Unity.Notifications.Emails;

[Authorize]
[ExposeServices(typeof(EmailLogAttachmentAppService), typeof(IEmailLogAttachmentAppService), typeof(IEmailLogAttachmentUploadService))]
public class EmailLogAttachmentAppService(
    IEmailLogAttachmentRepository emailLogAttachmentRepository,
    IEmailLogsRepository emailLogsRepository,
    EmailAttachmentService emailAttachmentService,
    IExternalUserLookupServiceProvider externalUserLookupServiceProvider,
    EmailComposerAccessChecker emailAccessChecker) : ApplicationService, IEmailLogAttachmentAppService, IEmailLogAttachmentUploadService
{

    public async Task<List<EmailLogAttachmentDto>> GetListByEmailLogIdAsync(Guid emailLogId)
    {
        return await GetListBydAsync(emailLogId, null);
    }

    public async Task<List<EmailLogAttachmentDto>> GetListByTemplateIdAsync(Guid templateId)
    {
        return await GetListBydAsync(null, templateId);
    }
        
    public async Task<List<EmailLogAttachmentDto>> GetListBydAsync(Guid? emailLogId, Guid? templateId)
    {
        var attachments = new List<EmailLogAttachment>();
        if (emailLogId.HasValue)
        {
            await emailAccessChecker.CheckEmailReadAsync(emailLogId.Value);
            attachments = await emailLogAttachmentRepository.GetByEmailLogIdAsync(emailLogId.Value);
        }
        else if (templateId.HasValue)
        {
            await AuthorizationService.CheckAsync(NotificationsPolicies.EmailOrTemplate);
            attachments = await emailLogAttachmentRepository.GetByTemplateIdAsync(templateId.Value);
        }

        var dtos = new List<EmailLogAttachmentDto>();

        foreach (var attachment in attachments)
        {
            dtos.Add(new EmailLogAttachmentDto
            {
                Id = attachment.Id,
                FileName = attachment.FileName,
                DisplayName = attachment.DisplayName,
                Time = attachment.Time,
                FileSize = attachment.FileSize,
                ContentType = attachment.ContentType,
                S3ObjectKey = attachment.S3ObjectKey,
                AttachedBy = await ResolveUserNameAsync(attachment.UserId)
            });
        }

        return dtos;
    }

    // Template attachments need Edit Email Templates and email attachments need Email (checked per branch).
    [Authorize(NotificationsPolicies.EmailOrTemplate)]
    public async Task DeleteAsync(Guid id)
    {
        // Idempotent delete: if already removed by another request, treat as success.
        var attachment = await emailLogAttachmentRepository.FindAsync(id);
        if (attachment == null)
        {
            return;
        }

        if (attachment.TemplateId.HasValue)
        {
            await AuthorizationService.CheckAsync(NotificationsPermissions.Email.Template.Default);
            await emailAttachmentService.DeleteAttachmentAsync(attachment);
            return;
        }

        await AuthorizationService.CheckAsync(NotificationsPermissions.Email.Default);

        if(attachment.EmailLogId == null)
        {
            throw new UserFriendlyException("Invalid email log ID.");
        }

        await emailAccessChecker.CheckDraftEditAsync(attachment.EmailLogId.Value);

        await emailAttachmentService.DeleteAttachmentAsync(attachment);
        await TouchEmailLogAsync(attachment.EmailLogId.Value);
    }

    public async Task<long> GetTotalFileSizeByEmailLogIdAsync(Guid? emailLogId, Guid? templateId)
    {
        if (emailLogId.HasValue)
        {
            await emailAccessChecker.CheckEmailReadAsync(emailLogId.Value);
        }
        else
        {
            await AuthorizationService.CheckAsync(NotificationsPermissions.Email.Template.Default);
        }
        return await emailAttachmentService.GetTotalFileSizeAsync(emailLogId, templateId);
    }

    // Not exposed over HTTP: this method takes raw fileName/content/contentType with none of the
    // allowlist/size/content-type validation AttachmentController enforces before calling it. It
    // must only ever be reached in-process, via IEmailLogAttachmentUploadService, from a caller
    // (AttachmentController) that has already run those checks - never directly by an HTTP client,
    // which would bypass validation entirely despite still needing the draft edit permission.
    [Authorize(NotificationsPolicies.EmailOrTemplate)]
    [RemoteService(false)]
    [NonAction]
    public async Task<EmailLogAttachmentDto> UploadAsync(Guid? emailLogId, Guid? templateId, Guid? tenantId, string fileName, byte[] content, string contentType)
    {
        if (emailLogId.HasValue)
        {
            await AuthorizationService.CheckAsync(NotificationsPermissions.Email.Default);
            await emailAccessChecker.CheckDraftEditAsync(emailLogId.Value);
        }
        else
        {
            await AuthorizationService.CheckAsync(NotificationsPermissions.Email.Template.Default);
        }
        var attachment = await emailAttachmentService.UploadUserAttachmentAsync(emailLogId, templateId, tenantId, fileName, content, contentType);

        if (emailLogId.HasValue)
        {
            await TouchEmailLogAsync(emailLogId.Value);
        }

        return new EmailLogAttachmentDto
        {
            Id = attachment.Id,
            FileName = attachment.FileName,
            DisplayName = attachment.DisplayName,
            Time = attachment.Time,
            FileSize = attachment.FileSize,
            ContentType = attachment.ContentType,
            S3ObjectKey = attachment.S3ObjectKey,
            AttachedBy = await ResolveUserNameAsync(attachment.UserId)
        };
    }

    // Attachments are a separate aggregate root, so uploading/deleting one doesn't automatically
    // bump the parent EmailLog's Last Modified stamp - touch it explicitly.
    private async Task TouchEmailLogAsync(Guid emailLogId)
    {
        var emailLog = await emailLogsRepository.GetAsync(emailLogId);
        emailLog.LastModificationTime = Clock.Now;
        await emailLogsRepository.UpdateAsync(emailLog, autoSave: true);
    }

    private async Task<string> ResolveUserNameAsync(Guid userId)
    {
        try
        {
            var user = await externalUserLookupServiceProvider.FindByIdAsync(userId);
            if (user == null) return string.Empty;

            var fullName = $"{user.Name} {user.Surname}".Trim();
            return string.IsNullOrEmpty(fullName) ? user.UserName : fullName;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to resolve username for UserId {UserId}", userId);
            return string.Empty;
        }
    }
}
