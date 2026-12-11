using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Text.Json;
using Unity.Flex.Web.Views.Shared.Components.RadioDefinitionWidget;
using Unity.Flex.Worksheets.Definitions;
using Volo.Abp.DependencyInjection;

namespace Unity.Flex.Web.Tests.Components
{
    [Collection(ComponentTestCollection.Name)]
    public class RadioDefinitionWidgetTests
    {
        private readonly IAbpLazyServiceProvider lazyServiceProvider;

        public RadioDefinitionWidgetTests(ComponentTestFixture fixture)
        {
            lazyServiceProvider = fixture.Services.GetRequiredService<IAbpLazyServiceProvider>();
        }

        [Fact]
        public async Task Should_KeepDistinctValueAndLabel_When_DefinitionHasSeparateValues()
        {
            var definition = JsonSerializer.Serialize(new RadioDefinition()
            {
                GroupLabel = "Approved?",
                Options =
                [
                    new RadioOption("Y", "Yes, approved"),
                    new RadioOption("N", "No")
                ]
            });

            var resultModel = await InvokeAsync(definition);

            resultModel.GroupLabel.ShouldBe("Approved?");
            resultModel.Options.Count.ShouldBe(2);
            resultModel.Options[0].Value.ShouldBe("Y");
            resultModel.Options[0].Label.ShouldBe("Yes, approved");
            resultModel.Options[1].Value.ShouldBe("N");
            resultModel.Options[1].Label.ShouldBe("No");
        }

        [Fact]
        public async Task Should_LoadValueAndLabel_When_LegacyDefinitionHasMatchingValues()
        {
            // Definitions saved before Value/Label were separated store the same text in both
            const string legacyDefinition = "{\"options\":[{\"value\":\"Option A\",\"label\":\"Option A\"},{\"value\":\"Option B\",\"label\":\"Option B\"}],\"label\":\"Pick one\"}";

            var resultModel = await InvokeAsync(legacyDefinition);

            resultModel.GroupLabel.ShouldBe("Pick one");
            resultModel.Options.Count.ShouldBe(2);
            resultModel.Options[0].Value.ShouldBe("Option A");
            resultModel.Options[0].Label.ShouldBe("Option A");
            resultModel.Options[1].Value.ShouldBe("Option B");
            resultModel.Options[1].Label.ShouldBe("Option B");
        }

        private async Task<RadioDefinitionViewModel> InvokeAsync(string definition)
        {
            var viewContext = new ViewContext
            {
                HttpContext = new DefaultHttpContext()
            };
            var viewComponentContext = new ViewComponentContext
            {
                ViewContext = viewContext
            };

            var viewComponent = new RadioDefinitionWidget()
            {
                ViewComponentContext = viewComponentContext,
                LazyServiceProvider = lazyServiceProvider
            };

            var result = await viewComponent.InvokeAsync(definition) as ViewViewComponentResult;
            var resultModel = result!.ViewData!.Model! as RadioDefinitionViewModel;
            resultModel.ShouldNotBeNull();
            return resultModel;
        }
    }
}
