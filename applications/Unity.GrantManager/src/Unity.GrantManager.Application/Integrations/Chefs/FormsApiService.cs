using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Volo.Abp;
using Volo.Abp.Security.Encryption;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Unity.Modules.Shared.Http;
using Unity.Modules.Shared.Utils;
using Microsoft.EntityFrameworkCore;

namespace Unity.GrantManager.Integrations.Chefs
{
    [IntegrationService] 
    [ExposeServices(typeof(IFormsApiService))]
    public class FormsApiService(
        IEndpointManagementAppService endpointManagementAppService,
        IApplicationFormRepository applicationFormRepository,
        IStringEncryptionService stringEncryptionService,
        IResilientHttpRequest resilientRestClient,
        ILogger<FormsApiService> logger) : GrantManagerAppService, IFormsApiService
    {
        private string? _chefsApiBaseUrl;

        private async Task<string> GetChefsApiBaseUrlAsync()
        {
            _chefsApiBaseUrl ??= await endpointManagementAppService.GetChefsApiBaseUrlAsync();
            return _chefsApiBaseUrl;
        }

        public async Task<JObject?> GetFormDataAsync(string chefsFormId, string chefsFormVersionId)
        {
            var applicationForm = await (await applicationFormRepository.GetQueryableAsync())
                .Where(s => s.ChefsApplicationFormGuid == chefsFormId)
                .OrderBy(s => s.CreationTime)
                .FirstOrDefaultAsync();

            if (applicationForm == null)
            {
                logger.LogWarning("No application form found for FormId: {FormId}", chefsFormId);
                return null;
            }

            string chefsApi = await GetChefsApiBaseUrlAsync();
            string url = $"{chefsApi}/forms/{chefsFormId}/versions/{chefsFormVersionId}";

            var response = await GetRequestAsync(url, applicationForm.ChefsApplicationFormGuid!, applicationForm.ApiKey!);
            return await ParseJsonResponseAsync(response);
        }

        public async Task<JObject> GetForm(Guid? formId, string chefsApplicationFormGuid, string encryptedApiKey)
        {
            if (string.IsNullOrWhiteSpace(chefsApplicationFormGuid) || string.IsNullOrWhiteSpace(encryptedApiKey))
            {
                throw new ArgumentException("Form GUID and API Key must be provided");
            }

            string chefsApi = await GetChefsApiBaseUrlAsync();
            string url = $"{chefsApi}/forms/{formId}";

            var response = await GetRequestAsync(url, chefsApplicationFormGuid, encryptedApiKey);
            return await ParseJsonResponseAsync(response) ?? [];
        }

        public async Task<JObject?> GetFormVersionDataAsync(Guid applicationFormId, string chefsFormVersionId)
        {
            var applicationForm = await applicationFormRepository.GetAsync(applicationFormId);

            if (applicationForm == null || string.IsNullOrEmpty(applicationForm.ChefsApplicationFormGuid))
            {
                logger.LogWarning("No application form or CHEFS configuration found for ApplicationFormId: {ApplicationFormId}", applicationFormId);
                return null;
            }

            string chefsApi = await GetChefsApiBaseUrlAsync();
            string url = $"{chefsApi}/forms/{applicationForm.ChefsApplicationFormGuid}/versions/{chefsFormVersionId}";

            var response = await GetRequestAsync(url, applicationForm.ChefsApplicationFormGuid!, applicationForm.ApiKey!);
            return await ParseJsonResponseAsync(response);
        }

        public async Task<JObject?> GetSubmissionDataAsync(Guid chefsFormId, Guid submissionId)
        {
            var applicationForm = await (await applicationFormRepository.GetQueryableAsync())
                .Where(s => s.ChefsApplicationFormGuid == chefsFormId.ToString())
                .OrderBy(s => s.CreationTime)
                .FirstOrDefaultAsync();

            if (applicationForm == null)
            {
                logger.LogWarning("No application form found for SubmissionId: {SubmissionId}", submissionId);
                return null;
            }

            string chefsApi = await GetChefsApiBaseUrlAsync();
            string url = $"{chefsApi}/submissions/{submissionId}";

            var response = await GetRequestAsync(url, applicationForm.ChefsApplicationFormGuid!, applicationForm.ApiKey!);
            return await ParseJsonResponseAsync(response);
        }

        private async Task<HttpResponseMessage> GetRequestAsync(string url, string chefsApplicationFormGuid, string encryptedApiKey)
        {
            if (string.IsNullOrWhiteSpace(encryptedApiKey))
                throw new ArgumentException("API key is missing or empty");

            var decryptedApiKey = stringEncryptionService.Decrypt(encryptedApiKey) ?? string.Empty;
            var sanitizedUrl = url.Replace(Environment.NewLine, string.Empty, StringComparison.Ordinal)
                                  .Replace("\n", string.Empty, StringComparison.Ordinal)
                                  .Replace("\r", string.Empty, StringComparison.Ordinal);
            var formGuidForLogging = chefsApplicationFormGuid;
            logger.LogInformation(
                "Sending GET request to {Url} using basic auth with FormGuid: {FormGuid}",
                sanitizedUrl,
                formGuidForLogging?.RemoveNewLines()
            );

            var response = await resilientRestClient.HttpAsync(
                HttpMethod.Get,
                url,
                null,
                null,
                basicAuth: (chefsApplicationFormGuid, decryptedApiKey)
            );

            if (!response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();
                logger.LogError(
                    "Request to {Url} failed with status {StatusCode} ({Reason}). Response: {Content}",
                    sanitizedUrl,
                    response.StatusCode,
                    response.ReasonPhrase,
                    content
                );
            }

            return response;
        }

        private static async Task<JObject?> ParseJsonResponseAsync(HttpResponseMessage response)
        {
            response.EnsureSuccessStatusCode();
            var content = await response.Content.ReadAsStringAsync();
            return string.IsNullOrWhiteSpace(content) ? null : JsonConvert.DeserializeObject<JObject>(content);
        }
    }
}
