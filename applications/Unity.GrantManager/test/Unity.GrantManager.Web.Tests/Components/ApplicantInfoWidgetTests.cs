using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using System;
using System.Threading.Tasks;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Web.Views.Shared.Components.ApplicantInfo;
using Unity.GrantManager.Locality;
using Volo.Abp.DependencyInjection;
using Xunit;
using Unity.GrantManager.ApplicationForms;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Web.Pages.ApplicantContact;

namespace Unity.GrantManager.Components
{
    [Collection(WebTestCollection.Name)]
    public class ApplicantInfoWidgetTests
    {
        private readonly IAbpLazyServiceProvider lazyServiceProvider;

        public ApplicantInfoWidgetTests(WebTestFixture fixture)
        {
            lazyServiceProvider = fixture.Services.GetRequiredService<IAbpLazyServiceProvider>();
        }

        [Theory]
        [InlineData("SigningAuthority", "Additional Signing Authority")]
        [InlineData("Primary", "Primary Contact")]
        public void LegacyRolesAreAvailableOnlyForTheExistingContact(string role, string label)
        {
            var model = new ApplicantInfoViewModel();
            model.ContactInfo.Role = role;
            model.ContactInfoRoleOptions.ShouldContain(option => option.Value == role && option.Text == label);
            model.Contact2RoleOptions.ShouldNotContain(option => option.Value == role);

            var edit = new ApplicantContactModalViewModel { Role = role };
            edit.EnsureRoleOptions();
            edit.RoleOptions.ShouldContain(option => option.Value == role && option.Text == label);
            new ApplicantContactModalViewModel().RoleOptions.ShouldNotContain(option => option.Value == role);
        }

        [Fact]
        public async Task ContactInfoReturnsStatus()
        {
            // Arrange
            var contactInfo = new ContactInfoDto 
            { 
                Role = "General",
                Name = "John Doe", 
                Title = "Doctor", 
                Email = "john.doe@email.local", 
                Phone = "+12501234567", 
                Phone2 = "+12501234567" 
            };
            
            var contact2 = new ContactInfoDto
            {
                Role = "Executive",
                Name = "Sam D", 
                Title = "Director", 
                Email = "sam.d@email.local", 
                Phone = "+12501234566", 
                Phone2 = "+12501234565"
            };
            
            var applicantInfoDto = new ApplicantInfoDto
            {
                ApplicantId = Guid.NewGuid(),
                ApplicationFormId = Guid.NewGuid(),
                ContactInfo = contactInfo,
                Contact2 = contact2,
                ApplicantAddresses = new()
                {
                    new ApplicantAddressDto
                    { 
                        AddressType = AddressType.MailingAddress,
                        Street = "some street",
                        Unit = "some unit",
                        City = "some city",
                        Province = "some province",
                        Postal = "some postal"                        
                    },
                    new ApplicantAddressDto
                    {
                        AddressType = AddressType.PhysicalAddress,
                        Street = "some street",
                        Unit = "some unit",
                        City = "some city",
                        Province = "some province",
                        Postal = "some postal"
                    }
                }
            };

            var appService = Substitute.For<IApplicationApplicantAppService>();
            appService.GetApplicantInfoTabAsync(Arg.Any<Guid>()).Returns(applicantInfoDto);
            var sectorService = Substitute.For<ISectorService>();

            var applicationElectoralDistrictAppService = Substitute.For<IElectoralDistrictService>();
            var applicationFormAppService = Substitute.For<IApplicationFormAppService>();
            applicationFormAppService.GetAsync(Arg.Any<Guid>()).Returns(new ApplicationFormDto
            {
                ElectoralDistrictAddressType = ApplicationForm.GetDefaultElectoralDistrictAddressType()
            });

            var viewContext = new ViewContext
            {
                HttpContext = new DefaultHttpContext()
            };
            var viewComponentContext = new ViewComponentContext
            {
                ViewContext = viewContext
            };

            var viewComponent = new ApplicantInfoViewComponent(appService, 
                sectorService,
                applicationElectoralDistrictAppService,
                applicationFormAppService)
            {
                ViewComponentContext = viewComponentContext,
                LazyServiceProvider = lazyServiceProvider
            };

            //Act
            var result = await viewComponent.InvokeAsync(Guid.NewGuid(), Guid.NewGuid()) as ViewViewComponentResult;
            ApplicantInfoViewModel? resultModel;

            resultModel = result!.ViewData!.Model! as ApplicantInfoViewModel;

            //Assert
            var expectedFullName = "John Doe";
            var expectedTitle = "Doctor";
            var expectedEmail = "john.doe@email.local";
            var expectedBusinessPhone = "+12501234567";
            var expectedCellPhone = "+12501234567";
            var expectedContact2Name = "Sam D";
            var expectedContact2Title = "Director";
            var expectedContact2Email = "sam.d@email.local";
            var expectedContact2BusinessPhone = "+12501234566";
            var expectedContact2CellPhone = "+12501234565";
            var expectedPhysicalAddressStreet = "some street";
            var expectedPhysicalAddressUnit = "some unit";
            var expectedPhysicalAddressCity = "some city";
            var expectedPhysicalAddressProvince = "some province";
            var expectedMailingAddressStreet = "some street";
            var expectedMailingAddressUnit = "some unit";
            var expectedMailingAddressCity = "some city";
            var expectedMailingAddressProvince = "some province";

            // Updated assertions to match the new structure with nested objects
            resultModel!.ContactInfo.Name.ShouldBe(expectedFullName);
            resultModel!.ContactInfo.Title.ShouldBe(expectedTitle);
            resultModel!.ContactInfo.Email.ShouldBe(expectedEmail);
            resultModel!.ContactInfo.Phone.ShouldBe(expectedBusinessPhone);
            resultModel!.ContactInfo.Phone2.ShouldBe(expectedCellPhone);
            resultModel!.ContactInfo.Role.ShouldBe("General");
            resultModel!.Contact2Info.Role.ShouldBe("Executive");
            resultModel!.ContactInfoRoleOptions.Count.ShouldBe(5);
            resultModel!.ContactInfoRoleOptions.ShouldContain(option => option.Value == "AdditionalContact");
            resultModel!.ContactInfoRoleOptions.ShouldContain(option => option.Value == "Contact2");
            resultModel!.ContactInfoRoleOptions.ShouldContain(option => option.Value == "Executive");
            resultModel!.ContactInfoRoleOptions.ShouldContain(option => option.Value == "Financial");
            resultModel!.ContactInfoRoleOptions.ShouldContain(option => option.Value == "General");
            resultModel!.Contact2Info.Name.ShouldBe(expectedContact2Name);
            resultModel!.Contact2Info.Title.ShouldBe(expectedContact2Title);
            resultModel!.Contact2Info.Email.ShouldBe(expectedContact2Email);
            resultModel!.Contact2Info.Phone.ShouldBe(expectedContact2BusinessPhone);
            resultModel!.Contact2Info.Phone2.ShouldBe(expectedContact2CellPhone);

            resultModel!.PhysicalAddress.Street.ShouldBe(expectedPhysicalAddressStreet);
            resultModel!.PhysicalAddress.City.ShouldBe(expectedPhysicalAddressCity);
            resultModel!.PhysicalAddress.Unit.ShouldBe(expectedPhysicalAddressUnit);
            resultModel!.PhysicalAddress.Province.ShouldBe(expectedPhysicalAddressProvince);

            resultModel!.MailingAddress.Street.ShouldBe(expectedMailingAddressStreet);
            resultModel!.MailingAddress.City.ShouldBe(expectedMailingAddressCity);
            resultModel!.MailingAddress.Unit.ShouldBe(expectedMailingAddressUnit);
            resultModel!.MailingAddress.Province.ShouldBe(expectedMailingAddressProvince);
        }
    }
}
