using NSubstitute;
using Shouldly;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.GrantManager.Integrations.Css;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Xunit;


namespace Unity.GrantManager.Identity
{
    public class UserImportAppServiceTests(ITestOutputHelper outputHelper) : GrantManagerApplicationTestBase(outputHelper)
    {
        private const string Subject = "5FBEE124D7524CA784BD7BB37D1C74D0";
        private const string StalePersonSubject = "66AA3D14C857424D95DB225DCE6C87DA";
        private const string Email = "aurelio.pascual@gov.bc.ca";

        private readonly ICssUsersApiService _cssUsersApiService = Substitute.For<ICssUsersApiService>();
        private readonly IPersonRepository _personRepository = Substitute.For<IPersonRepository>();
        private readonly IIdentityUserRepository _identityUserRepository = Substitute.For<IIdentityUserRepository>();
        private readonly Guid _userId = Guid.NewGuid();

        [Fact]
        public async Task SearchForRenameAsync_Should_Return_Directory_User_When_Guid_Lookup_Matches()
        {
            var service = CreateService();
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(DirectoryUser()));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            result[0].UserGuid.ShouldBe(Subject);
            result[0].Username.ShouldBe("APASCUAL");
            result[0].DisplayName.ShouldBe("Pascual, Aurelio JEG:EX");
            await _cssUsersApiService.DidNotReceiveWithAnyArgs().SearchUsersAsync(default!);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Retry_With_Lowercase_Guid_When_Uppercase_Lookup_Misses()
        {
            var service = CreateService();
            _cssUsersApiService.FindUserAsync("IDIR", Subject.ToLowerInvariant()).Returns(Found(DirectoryUser()));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            result[0].UserGuid.ShouldBe(Subject);
            await _cssUsersApiService.DidNotReceiveWithAnyArgs().SearchUsersAsync(default!);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Fall_Back_To_Email_Search_When_Guid_Lookup_Misses()
        {
            var service = CreateService();
            _cssUsersApiService.SearchUsersAsync("IDIR", null, null, Email).Returns(Found(DirectoryUser()));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            result[0].UserGuid.ShouldBe(Subject);
            result[0].Email.ShouldBe(Email);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Fall_Back_To_Name_Search_When_Email_Is_Placeholder()
        {
            var placeholderEmail = $"{Guid.Empty}@APASCUAL";
            var service = CreateService(email: placeholderEmail);
            _cssUsersApiService.SearchUsersAsync("IDIR", "Aurelio", "Pascual", null).Returns(Found(DirectoryUser()));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            await _cssUsersApiService.DidNotReceive().SearchUsersAsync("IDIR", null, null, placeholderEmail);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Match_On_Sso_Username_When_IdirUserGuid_Is_Missing()
        {
            var service = CreateService();
            var user = DirectoryUser(idirUserGuid: null, ssoUsername: $"{Subject.ToLowerInvariant()}@azureidir");
            _cssUsersApiService.SearchUsersAsync("IDIR", null, null, Email).Returns(Found(user));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            result[0].UserGuid.ShouldBe(Subject);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Use_User_Account_Subject_When_Person_Subject_Is_Stale()
        {
            var service = CreateService(oidcSub: StalePersonSubject, userOidcSub: Subject);
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(DirectoryUser()));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
            result[0].UserGuid.ShouldBe(Subject);
            await _cssUsersApiService.DidNotReceive().FindUserAsync(Arg.Any<string>(), StalePersonSubject);
        }

        [Fact]
        public async Task RenameUserAsync_Should_Repair_Stale_Person_Subject_From_User_Account()
        {
            var service = CreateService(oidcSub: StalePersonSubject, userOidcSub: Subject, displayName: "Pascual, Aurelio JEDI:EX");
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(DirectoryUser()));

            await service.RenameUserAsync(new RenameUserDto { UserId = _userId, NewUserGuid = Subject });

            await _personRepository.Received(1).UpdateAsync(
                Arg.Is<Person>(p => p.OidcSub == Subject && p.OidcDisplayName == "Pascual, Aurelio JEG:EX"),
                true,
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task RenameUserAsync_Should_Repair_Stale_Person_Subject_Even_When_Details_Are_Unchanged()
        {
            var service = CreateService(oidcSub: StalePersonSubject, userOidcSub: Subject);
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(DirectoryUser()));

            await service.RenameUserAsync(new RenameUserDto { UserId = _userId, NewUserGuid = Subject });

            await _personRepository.Received(1).UpdateAsync(
                Arg.Is<Person>(p => p.OidcSub == Subject),
                true,
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Exclude_Directory_Users_With_A_Different_Subject()
        {
            var service = CreateService();
            var otherGuid = "0123456789ABCDEF0123456789ABCDEF";
            var otherUser = DirectoryUser(idirUserGuid: otherGuid, ssoUsername: $"{otherGuid.ToLowerInvariant()}@idir");
            _cssUsersApiService.SearchUsersAsync("IDIR", null, null, Email).Returns(Found(otherUser));
            _cssUsersApiService.SearchUsersAsync("IDIR", "Aurelio", "Pascual", null).Returns(Found(otherUser));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.ShouldBeEmpty();
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Deduplicate_The_Same_Account_Returned_From_Both_Directories()
        {
            var service = CreateService();
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(
                DirectoryUser(),
                DirectoryUser(ssoUsername: $"{Subject.ToLowerInvariant()}@azureidir")));

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.Count.ShouldBe(1);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Return_Empty_Without_Calling_Directory_When_Person_Has_No_Subject()
        {
            var service = CreateService(oidcSub: string.Empty);

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.ShouldBeEmpty();
            await _cssUsersApiService.DidNotReceiveWithAnyArgs().FindUserAsync(default!, default!);
            await _cssUsersApiService.DidNotReceiveWithAnyArgs().SearchUsersAsync(default!);
        }

        [Fact]
        public async Task SearchForRenameAsync_Should_Return_Empty_When_Directory_Requests_Fail()
        {
            var service = CreateService();
            _cssUsersApiService.FindUserAsync(default!, default!).ReturnsForAnyArgs(Failed());
            _cssUsersApiService.SearchUsersAsync(default!).ReturnsForAnyArgs(Failed());

            var result = await service.SearchForRenameAsync(RenameSearch());

            result.ShouldBeEmpty();
        }

        [Fact]
        public async Task RenameUserAsync_Should_Apply_Directory_Details_When_Found_Via_Email_Fallback()
        {
            var service = CreateService(displayName: "Pascual, Aurelio JEDI:EX");
            _cssUsersApiService.SearchUsersAsync("IDIR", null, null, Email).Returns(Found(DirectoryUser()));

            await service.RenameUserAsync(new RenameUserDto { UserId = _userId, NewUserGuid = Subject });

            await _identityUserRepository.Received(1).UpdateAsync(
                Arg.Is<IdentityUser>(u => u.GetProperty<string>("DisplayName") == "Pascual, Aurelio JEG:EX"),
                true,
                Arg.Any<CancellationToken>());
            await _personRepository.Received(1).UpdateAsync(
                Arg.Is<Person>(p => p.OidcDisplayName == "Pascual, Aurelio JEG:EX"
                    && p.FullName == "Aurelio Pascual"
                    && p.Badge == "PA"),
                true,
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task RenameUserAsync_Should_Throw_When_Selected_Guid_Is_Not_The_Persons_Directory_Account()
        {
            var service = CreateService();
            _cssUsersApiService.FindUserAsync("IDIR", Subject).Returns(Found(DirectoryUser()));

            await Should.ThrowAsync<UserFriendlyException>(() => service.RenameUserAsync(new RenameUserDto
            {
                UserId = _userId,
                NewUserGuid = "0123456789ABCDEF0123456789ABCDEF"
            }));

            await _identityUserRepository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default, TestContext.Current.CancellationToken);
            await _personRepository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task RenameUserAsync_Should_Throw_When_No_Directory_Account_Matches_The_Subject()
        {
            var service = CreateService();

            await Should.ThrowAsync<UserFriendlyException>(() => service.RenameUserAsync(new RenameUserDto
            {
                UserId = _userId,
                NewUserGuid = Subject
            }));

            await _personRepository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default, TestContext.Current.CancellationToken);
        }

        private UserImportAppService CreateService(
            string oidcSub = Subject,
            string email = Email,
            string displayName = "Pascual, Aurelio JEG:EX",
            string? userOidcSub = null)
        {
            var person = new Person
            {
                Id = _userId,
                OidcSub = oidcSub,
                OidcDisplayName = displayName,
                FullName = "Aurelio Pascual",
                Badge = "PA"
            };
            _personRepository.GetAsync(_userId, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(person);

            var identityUser = new IdentityUser(_userId, "APASCUAL", email)
            {
                Name = "Aurelio",
                Surname = "Pascual"
            };
            identityUser.SetProperty("DisplayName", displayName);
            if (userOidcSub != null)
            {
                identityUser.SetProperty("OidcSub", userOidcSub);
            }
            _identityUserRepository.GetAsync(_userId, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(identityUser);

            _cssUsersApiService.FindUserAsync(default!, default!).ReturnsForAnyArgs(Found());
            _cssUsersApiService.SearchUsersAsync(default!).ReturnsForAnyArgs(Found());

            // IdentityUserManager is only used when the username or email changes, which these tests avoid
            var service = new UserImportAppService(
                _cssUsersApiService,
                Substitute.For<ICurrentTenant>(),
                null!,
                _personRepository,
                Substitute.For<IUserAccountsRepository>(),
                _identityUserRepository,
                Substitute.For<IDataFilter>())
            {
                LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
            };

            return service;
        }

        private RenameUserSearchDto RenameSearch() => new() { UserId = _userId, Directory = "IDIR" };

        private static CssUser DirectoryUser(
            string? idirUserGuid = Subject,
            string? ssoUsername = null)
        {
            return new CssUser
            {
                Username = ssoUsername ?? $"{Subject.ToLowerInvariant()}@idir",
                FirstName = "Aurelio",
                LastName = "Pascual",
                Email = Email,
                Attributes = new CssUserAttributes
                {
                    IdirUserGuid = idirUserGuid == null ? null : [idirUserGuid],
                    IdirUsername = ["APASCUAL"],
                    DisplayName = ["Pascual, Aurelio JEG:EX"]
                }
            };
        }

        private static UserSearchResult Found(params CssUser[] users) => new() { Success = true, Data = users };

        private static UserSearchResult Failed() => new() { Success = false, Error = "CSS API request failed", Data = [] };
    }
}
