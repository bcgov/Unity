using System.ComponentModel.DataAnnotations;

namespace Unity.GrantManager.Web.Views.Shared.Components.ApplicantInfo;

public class Contact2ViewModel
{
    [Display(Name = "ApplicationContact:Type")]
    public string? Role { get; set; }

    [Display(Name = "ApplicantInfoView:ApplicantInfo.Contact2Name")]
    [MaxLength(600, ErrorMessage = "Must be a maximum of 600 characters")]
    public string? Name { get; set; }

    [Display(Name = "ApplicantInfoView:ApplicantInfo.Contact2Title")]
    public string? Title { get; set; }

    [Display(Name = "ApplicantInfoView:ApplicantInfo.Contact2Email")]
    [DataType(DataType.EmailAddress, ErrorMessage = "Provided email is not valid")]
    public string? Email { get; set; }

    [Display(Name = "ApplicantInfoView:ApplicantInfo.Contact2BusinessPhone")]
    [DataType(DataType.PhoneNumber, ErrorMessage = "Invalid Phone Number")]
    [RegularExpression(@"^(\+\s?)?((?<!\+.*)\(\+?\d+([\s\-\.]?\d+)?\)|\d+)([\s\-\.]?(\(\d+([\s\-\.]?\d+)?\)|\d+))*(\s?(x|ext\.?)\s?\d+)?$", ErrorMessage = "Invalid Phone Number.")]
    public string? Phone { get; set; }

    [Display(Name = "ApplicantInfoView:ApplicantInfo.Contact2CellPhone")]
    [DataType(DataType.PhoneNumber, ErrorMessage = "Invalid Phone Number")]
    [RegularExpression(@"^(\+\s?)?((?<!\+.*)\(\+?\d+([\s\-\.]?\d+)?\)|\d+)([\s\-\.]?(\(\d+([\s\-\.]?\d+)?\)|\d+))*(\s?(x|ext\.?)\s?\d+)?$", ErrorMessage = "Invalid Phone Number.")]
    public string? Phone2 { get; set; }
}

