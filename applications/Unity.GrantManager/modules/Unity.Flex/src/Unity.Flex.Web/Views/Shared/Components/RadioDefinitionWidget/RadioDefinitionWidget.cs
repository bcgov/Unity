using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using Volo.Abp.AspNetCore.Mvc.UI.Widgets;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Unity.Flex.Worksheets.Definitions;
using System.Text.Json;
using System.Linq;
using Volo.Abp;
using Unity.Flex.Web.Views.Shared.Components.Common;

namespace Unity.Flex.Web.Views.Shared.Components.RadioDefinitionWidget
{
    [ViewComponent(Name = "RadioDefinitionWidget")]
    [Widget(
        RefreshUrl = "../Flex/Widgets/RadioDefinition/Refresh",
        ScriptTypes = [typeof(RadioDefinitionWidgetScriptBundleContributor)],
        StyleTypes = [typeof(RadioDefinitionWidgetStyleBundleContributor)],
        AutoInitialize = true)]
    public partial class RadioDefinitionWidget : KeyValueComponentDefinition
    {
        internal static object? ParseFormValues(IFormCollection form)
        {
            var groupLabel = form["GroupLabel"].ToString();
            if (string.IsNullOrWhiteSpace(groupLabel))
            {
                throw new UserFriendlyException("Group Label should not be empty!");
            }

            var values = form["RadioValues"];
            var labels = form["RadioLabels"];

            ValidateInputCounts(values, labels, KeyValueType.Labels);
            ValidateKeysUnique(values);
            ValidateKeysFormat(values);

            if (values.Count != labels.Count || labels.Any(string.IsNullOrWhiteSpace))
            {
                throw new UserFriendlyException("There are empty Labels captured which are required");
            }

            var radioDefinition = new RadioDefinition
            {
                GroupLabel = groupLabel,
                Options = []
            };

            for (var indx = 0; indx < values.Count; indx++)
            {
                radioDefinition.Options.Add(new RadioOption(values[indx]!, labels[indx]!));
            }

            return radioDefinition;
        }

        public override async Task<IViewComponentResult> InvokeAsync(string? definition)
        {
            if (definition != null)
            {
                RadioDefinition? radioDefinition = JsonSerializer.Deserialize<RadioDefinition>(definition);
                if (radioDefinition != null)
                {
                    return View(await Task.FromResult(new RadioDefinitionViewModel()
                    {
                        Definition = definition,
                        Type = Flex.Worksheets.CustomFieldType.Radio,
                        GroupLabel = radioDefinition.GroupLabel,
                        Options = radioDefinition.Options
                    }));
                }
            }

            return View(await Task.FromResult(new RadioDefinitionViewModel()));
        }
    }

    public class RadioDefinitionWidgetStyleBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files
              .AddIfNotContains("/Views/Shared/Components/RadioDefinitionWidget/Default.css");
        }
    }

    public class RadioDefinitionWidgetScriptBundleContributor : BundleContributor
    {
        public override void ConfigureBundle(BundleConfigurationContext context)
        {
            context.Files
                .AddIfNotContains("/Views/Shared/Components/Common/KeyValueComponents.js");

            context.Files
              .AddIfNotContains("/Views/Shared/Components/RadioDefinitionWidget/Default.js");
        }
    }
}
