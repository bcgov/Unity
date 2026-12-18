using System;

namespace Unity.GrantManager.ApplicationForms;

/// <summary>
/// The Unity form a CHEFS Form ID is already linked to, if any. When
/// <see cref="ApplicationFormId"/> is null the CHEFS form is free to register.
/// </summary>
[Serializable]
public class ChefsFormRegistrationDto
{
    public Guid? ApplicationFormId { get; set; }
    public string? ApplicationFormName { get; set; }
    public bool IsDeleted { get; set; }
}
