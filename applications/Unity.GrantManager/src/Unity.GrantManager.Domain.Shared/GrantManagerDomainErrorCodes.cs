namespace Unity.GrantManager;

public static class GrantManagerDomainErrorCodes
{
    /* You can add your business exception error codes here, as constants */
    public const string OrganizationNameAlreadyExists = "GrantManager:OrganizationNameAlreadyExists";
    public const string GrantProgramNameAlreadyExists = "GrantManager:GrantProgramNameAlreadyExists";
    public const string UserNotFound = "GrantManager:UserNotFound";

    /* APPLICATIONS */
    public const string ApplicationNotFound = "GrantManager:ApplicationNotFound";
    public const string DueDateInPast = "GrantManager:DueDateInPast";
    public const string DecisionDateInFuture = "GrantManager:DecisionDateInFuture";
    public const string ApprovedAmountRequired = "GrantManager:ApprovedAmountRequired";
    public const string ApprovedAmountRequiredForApproval = "GrantManager:ApprovedAmountRequiredForApproval";
    public const string RecommendedAmountRequired = "GrantManager:RecommendedAmountRequired";
    public const string ProjectInfoZonesNotEnabled = "GrantManager:ProjectInfoZonesNotEnabled";
    public const string AttachmentResyncFailed = "GrantManager:AttachmentResyncFailed";

    /* OFF-HOURS ACCESS */
    public const string RegularHoursStartMustBeBeforeEnd = "GrantManager:RegularHoursStartMustBeBeforeEnd";
    public const string RegularHoursWorkingDayRequired = "GrantManager:RegularHoursWorkingDayRequired";
    public const string OffHoursReportRecipientRequired = "GrantManager:OffHoursReportRecipientRequired";
    public const string OffHoursReportRecipientInvalid = "GrantManager:OffHoursReportRecipientInvalid";
    public const string OffHoursReportNotSent = "GrantManager:OffHoursReportNotSent";

    /* TAGS */
    public const string TagNameAlreadyExists = "GrantManager:TagNameAlreadyExists";
    public const string TagNameUnchanged = "GrantManager:TagNameUnchanged";

    /* CONTACTS */
    public const string ContactNotFound = "GrantManager:ContactNotFound";

    /* ASSESSMENTS */
    public const string AssessmentNotFound = "GrantManager:AssessmentNotFound";
    public const string CannotModifyAiAssessment = "GrantManager:CannotModifyAiAssessment";
    public const string CannotCloneNonAiAssessment = "GrantManager:CannotCloneNonAiAssessment";
    public const string AssessmentUserAssignmentAlreadyExists = "GrantManager:AssessmentUserAssignmentAlreadyExists";
    public const string StartAssessmentPermissionRequired = "GrantManager:StartAssessmentPermissionRequired";
    public const string CantCreateAssessmentForClosedApplication = "GrantManager:CantCreateAssessmentForClosedApplication";
    public const string CantUpdateAssessmentForClosedApplication = "GrantManager:CantUpdateAssessmentForClosedApplication";
    public const string CantCreateAssessmentForFinalStateApplication = "GrantManager:CantCreateAssessmentForFinalStateApplication";

    /* COMMENTS */
    public const string NotCommentOwner = "GrantManager:NotCommentOwner";

    /* PAYMENT CONFIGURATION */
    public const string PayableFormRequiresHierarchy = "GrantManager:PayableFormRequiresHierarchy";
    public const string ChildFormRequiresParentForm = "GrantManager:ChildFormRequiresParentForm";
    public const string ChildFormCannotReferenceSelf = "GrantManager:ChildFormCannotReferenceSelf";
    public const string ParentFormUnavailable = "GrantManager:ParentFormUnavailable";

    /* CHEFS FORM REGISTRATION */
    public const string ChefsFormInitializationFailed = "GrantManager:ChefsFormInitializationFailed";
    public const string ChefsFormAlreadyRegistered = "GrantManager:ChefsFormAlreadyRegistered";
    public const string ChefsFormBelongsToDeletedForm = "GrantManager:ChefsFormBelongsToDeletedForm";

    /* APPLICANT PORTAL EXTERNAL LINKS */
    public const string RenewalLinkRequiredForVisibility = "GrantManager:RenewalLinkRequiredForVisibility";
    public const string RenewalLinkInvalidUri = "GrantManager:RenewalLinkInvalidUri";
    public const string RelatedLinkInvalidUri = "GrantManager:RelatedLinkInvalidUri";
    public const string TooManyRelatedLinks = "GrantManager:TooManyRelatedLinks";

    /* APPLICANT ADDRESSES */
    public const string AddressApplicantUnavailable = "GrantManager:AddressApplicantUnavailable";
    public const string AddressApplicationRequired = "GrantManager:AddressApplicationRequired";
    public const string AddressApplicationChanged = "GrantManager:AddressApplicationChanged";
    public const string PhysicalAddressStreetRequired = "GrantManager:PhysicalAddressStreetRequired";
    public const string MailingAddressStreetRequired = "GrantManager:MailingAddressStreetRequired";
    public const string PhysicalAddressAlreadyExists = "GrantManager:PhysicalAddressAlreadyExists";
    public const string MailingAddressAlreadyExists = "GrantManager:MailingAddressAlreadyExists";
    public const string AddressNotEditable = "GrantManager:AddressNotEditable";
    public const string AddressStreetRequired = "GrantManager:AddressStreetRequired";
    public const string AddressNotFound = "GrantManager:AddressNotFound";

    /* APPLICANT MERGE */
    public const string ApplicantMergeSameApplicant = "GrantManager:ApplicantMergeSameApplicant";
    public const string ApplicantMergeApplicantUnavailable = "GrantManager:ApplicantMergeApplicantUnavailable";
    public const string ApplicantMergeInvalidSelection = "GrantManager:ApplicantMergeInvalidSelection";
    public const string ApplicantMergeInvalidSupplier = "GrantManager:ApplicantMergeInvalidSupplier";
    public const string ApplicantMergeInvalidHistory = "GrantManager:ApplicantMergeInvalidHistory";
    public const string ApplicantMergeAlreadyReversed = "GrantManager:ApplicantMergeAlreadyReversed";
    public const string ApplicantMergeNotLatest = "GrantManager:ApplicantMergeNotLatest";
    public const string ApplicantMergeStateChanged = "GrantManager:ApplicantMergeStateChanged";
    public const string ApplicantMergeRelatedRecordsChanged = "GrantManager:ApplicantMergeRelatedRecordsChanged";
    public const string ApplicantMergePendingPayments = "GrantManager:ApplicantMergePendingPayments";
    public const string ProjectInfoBackfillTenantRequired = "GrantManager:ProjectInfoBackfillTenantRequired";
    public const string ProjectInfoBackfillTenantAccessDenied = "GrantManager:ProjectInfoBackfillTenantAccessDenied";
}
