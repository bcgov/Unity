using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using Unity.Notifications.EmailAddresses;
using Unity.Notifications.EmailGroups;
using Unity.Notifications.Templates;
using Volo.Abp.Data;
using Volo.Abp.Settings;
using Xunit;

namespace Unity.Notifications;

public class NotificationsDataSeedContributorTests
{
    [Fact]
    public async Task Seed_UpdatesExistingContactTwoMappingsWithoutAddingDuplicates()
    {
        var variables = new List<TemplateVariable>
        {
            new() { Token = "contact_name", Name = "Contact Full Name", MapTo = "contactFullName", TemplateType = TemplateTypes.Application },
            new() { Token = "contact2_name", Name = "Contact 2 Full Name", MapTo = "signingAuthorityFullName", TemplateType = TemplateTypes.Application },
            new() { Token = "contact2_title", MapTo = "signingAuthorityTitle", TemplateType = TemplateTypes.Application }
        };
        var variableRepository = Substitute.For<ITemplateVariablesRepository>();
        variableRepository.GetListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(variables);
        variableRepository.InsertAsync(Arg.Any<TemplateVariable>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var variable = call.Arg<TemplateVariable>();
                variables.Add(variable);
                return variable;
            });
        variableRepository.UpdateAsync(Arg.Any<TemplateVariable>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<TemplateVariable>());

        var groups = Substitute.For<IEmailGroupsRepository>();
        groups.GetListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(new List<EmailGroup>());
        // The test-base assembly also declares a seeder with the same full name.
        var seederType = typeof(TemplateVariable).Assembly.GetType(
            "Unity.Notifications.NotificationsDataSeedContributor", throwOnError: true)!;
        var seeder = (IDataSeedContributor)Activator.CreateInstance(
            seederType,
            variableRepository,
            groups,
            Substitute.For<IEmailAddressConfigurationsRepository>(),
            Substitute.For<ISettingProvider>())!;

        var context = new DataSeedContext(Guid.NewGuid());
        await seeder.SeedAsync(context);
        await seeder.SeedAsync(context);

        variables.Single(v => v.Token == "contact_name").MapTo.ShouldBe("contactName");
        variables.Single(v => v.Token == "contact_name").Name.ShouldBe("Contact Name");
        variables.Single(v => v.Token == "contact2_name").MapTo.ShouldBe("contact2Name");
        variables.Single(v => v.Token == "contact2_name").Name.ShouldBe("Contact 2 Name");
        variables.Single(v => v.Token == "contact2_title").MapTo.ShouldBe("contact2Title");
        variables.ShouldNotContain(v => v.Token == "contact_full_name" || v.Token == "contact2_full_name"
            || v.Token == "signing_authority_full_name" || v.Token == "signing_authority_title");
    }
}
