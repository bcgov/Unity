using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.GrantManager.Applications;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Payments;
using Unity.Payments.PaymentRequests;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Widgets;
using Volo.Abp.Features;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.ObjectMapping;

namespace Unity.GrantManager.Web.Views.Shared.Components.ApplicantSubmissions
{
    [Widget(
        RefreshUrl = "Widget/ApplicantSubmissions/Refresh",
        ScriptTypes = new[] { typeof(ApplicantSubmissionsScriptBundleContributor) },
        StyleTypes = new[] { typeof(ApplicantSubmissionsStyleBundleContributor) },
        AutoInitialize = true)]
    public class ApplicantSubmissionsViewComponent : AbpViewComponent
    {
        private readonly IApplicationRepository _applicationRepository;
        private readonly IRepository<ApplicationContact, Guid> _applicationContactRepository;
        private readonly IObjectMapper _objectMapper;
        private readonly IFeatureChecker _featureChecker;
        private readonly IPaymentRequestAppService _paymentRequestService;

        public ApplicantSubmissionsViewComponent(
            IApplicationRepository applicationRepository,
            IRepository<ApplicationContact, Guid> applicationContactRepository,
            IObjectMapper objectMapper,
            IFeatureChecker featureChecker,
            IPaymentRequestAppService paymentRequestService)
        {
            _applicationRepository = applicationRepository;
            _applicationContactRepository = applicationContactRepository;
            _objectMapper = objectMapper;
            _featureChecker = featureChecker;
            _paymentRequestService = paymentRequestService;
        }

        public async Task<IViewComponentResult> InvokeAsync(Guid applicantId)
        {
            if (applicantId == Guid.Empty)
            {
                return View(new ApplicantSubmissionsViewModel
                {
                    ApplicantId = applicantId,
                    Submissions = []
                });
            }

            // Query applications
            var applications = await _applicationRepository.GetByApplicantIdAsync(applicantId);

            var applicationIds = applications.Select(app => app.Id).ToList();
            var applicationContacts = await _applicationContactRepository.GetListAsync(c =>
                    applicationIds.Contains(c.ApplicationId)
                    && (c.ContactType == ApplicationContactOptionList.ContactInformation
                        || c.ContactType == ApplicationContactOptionList.Contact2));
            var contactInfoByApplication = applicationContacts
                .Where(c => c.ContactType == ApplicationContactOptionList.ContactInformation)
                .GroupBy(c => c.ApplicationId)
                .ToDictionary(group => group.Key, group => group.First());
            var contact2ByApplication = applicationContacts
                .Where(c => c.ContactType == ApplicationContactOptionList.Contact2)
                .GroupBy(c => c.ApplicationId)
                .ToDictionary(group => group.Key, group => group.First());
            var paymentsFeatureEnabled = await _featureChecker.IsEnabledAsync(PaymentConsts.UnityPaymentsFeature);

            Dictionary<Guid, ApplicationPaymentRollupDto> paymentRollupBatch = [];
            if (paymentsFeatureEnabled && applicationIds.Count > 0)
            {
                paymentRollupBatch = await _paymentRequestService.GetApplicationPaymentRollupBatchAsync(applicationIds);
            }

            // Map to DTOs (similar to GrantApplicationAppService.GetListAsync)
            var submissionDtos = applications.Select(app =>
            {
                var dto = _objectMapper.Map<Application, GrantApplicationDto>(app);
                contact2ByApplication.TryGetValue(app.Id, out var contact2);
                ApplicationContactDtoMapper.SetContact2(dto, contact2);

                // Map related entities
                dto.Status = app.ApplicationStatus?.InternalStatus ?? string.Empty;
                dto.Category = app.ApplicationForm?.Category ?? string.Empty;
                dto.SubStatusDisplayValue = MapSubstatusDisplayValue(dto.SubStatus ?? string.Empty);
                dto.DeclineRational = MapDeclineRationalDisplayValue(dto.DeclineRational ?? string.Empty);
                dto.Applicant = app.Applicant != null
                    ? _objectMapper.Map<Applicant, GrantApplicationApplicantDto>(app.Applicant)
                    : new GrantApplicationApplicantDto();
                dto.OrganizationName = app.Applicant?.OrgName ?? string.Empty;
                dto.NonRegOrgName = app.Applicant?.NonRegOrgName ?? string.Empty;
                dto.OrganizationType = app.Applicant?.OrganizationType ?? string.Empty;
                if (contactInfoByApplication.TryGetValue(app.Id, out var contactInfo))
                {
                    dto.ContactName = contactInfo.ContactName;
                    dto.ContactEmail = contactInfo.ContactEmail;
                    dto.ContactTitle = contactInfo.ContactTitle;
                    dto.ContactBusinessPhone = contactInfo.ContactWorkPhone;
                    dto.ContactCellPhone = contactInfo.ContactMobilePhone;
                }
                else
                {
                    dto.ContactName = app.ApplicantAgent?.Name;
                    dto.ContactEmail = app.ApplicantAgent?.Email;
                    dto.ContactTitle = app.ApplicantAgent?.Title;
                    dto.ContactBusinessPhone = app.ApplicantAgent?.Phone;
                    dto.ContactCellPhone = app.ApplicantAgent?.Phone2;
                }

                // Map tags and assignees
                if (app.ApplicationTags != null && app.ApplicationTags.Count != 0)
                {
                    dto.ApplicationTag = _objectMapper.Map<System.Collections.Generic.List<ApplicationTags>, System.Collections.Generic.List<ApplicationTagsDto>>([.. app.ApplicationTags]);
                }
                else
                {
                    dto.ApplicationTag = [];
                }

                // Map owner
                if (app.Owner != null)
                {
                    dto.Owner = new GrantApplicationAssigneeDto
                    {
                        Id = app.Owner.Id,
                        FullName = app.Owner.FullName ?? string.Empty
                    };
                }
                else
                {
                    dto.Owner = new GrantApplicationAssigneeDto();
                }

                // Map assignees
                var assigneeDtos = new System.Collections.Generic.List<GrantApplicationAssigneeDto>();
                if (app.ApplicationAssignments != null && app.ApplicationAssignments.Count != 0)
                {
                    foreach (var assignment in app.ApplicationAssignments)
                    {
                        assigneeDtos.Add(new GrantApplicationAssigneeDto
                        {
                            ApplicationId = assignment.ApplicationId,
                            AssigneeId = assignment.AssigneeId,
                            FullName = assignment.Assignee?.FullName ?? string.Empty,
                            Id = assignment.Id,
                            Duty = assignment.Duty
                        });
                    }
                }
                dto.Assignees = assigneeDtos;

                if (paymentsFeatureEnabled && paymentRollupBatch.Count > 0)
                {
                    paymentRollupBatch.TryGetValue(app.Id, out var paymentRollup);
                    dto.PaymentInfo = new PaymentInfoDto
                    {
                        ApprovedAmount = app.ApprovedAmount,
                        TotalPaid = paymentRollup?.TotalPaid ?? 0
                    };
                }

                return dto;
            }).ToList();

            var viewModel = new ApplicantSubmissionsViewModel
            {
                ApplicantId = applicantId,
                Submissions = submissionDtos
            };

            return View(viewModel);
        }

        private static string MapSubstatusDisplayValue(string subStatus)
        {
            if (string.IsNullOrWhiteSpace(subStatus)) return string.Empty;
            return AssessmentResultsOptionsList.SubStatusActionList.TryGetValue(subStatus, out var value)
                ? value ?? string.Empty
                : string.Empty;
        }

        private static string MapDeclineRationalDisplayValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return AssessmentResultsOptionsList.DeclineRationalActionList.TryGetValue(value, out var displayValue)
                ? displayValue ?? string.Empty
                : string.Empty;
        }
    }

    public class ApplicantSubmissionsScriptBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files.AddIfNotContains("/Views/Shared/Components/ApplicantSubmissions/Default.js");
        }
    }

    public class ApplicantSubmissionsStyleBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files.AddIfNotContains("/Views/Shared/Components/ApplicantSubmissions/Default.css");
        }
    }
}
