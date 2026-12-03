using System.Text.Json;
using Shouldly;
using Unity.Flex;
using Unity.Flex.Scoresheets;
using Unity.Flex.Scoresheets.Enums;
using Unity.Flex.Worksheets;
using Unity.Flex.Worksheets.Definitions;
using Xunit;

namespace Unity.Flex.Application.Tests.Worksheets;

public class DefinitionResolverTests
{
    [Fact]
    public void Resolve_Should_Preserve_JsonObject_When_Definition_Is_JsonElement()
    {
        using var document = JsonDocument.Parse("""{"required":true,"maxLength":100}""");

        var definition = DefinitionResolver.Resolve(CustomFieldType.Text, document.RootElement);

        definition.ShouldBe("""{"required":true,"maxLength":100}""");
        definition.ConvertDefinition(CustomFieldType.Text)!.Required.ShouldBeTrue();
    }

    [Theory]
    [InlineData(QuestionType.Number, """{"min":2,"max":6,"required":true}""")]
    [InlineData(QuestionType.Text, """{"minLength":2,"maxLength":6,"required":true}""")]
    [InlineData(QuestionType.YesNo, """{"yes_value":10,"no_value":-5,"required":true}""")]
    [InlineData(QuestionType.SelectList, """{"options":[],"required":true}""")]
    [InlineData(QuestionType.TextArea, """{"rows":4,"required":true}""")]
    public void Resolve_Should_Preserve_Question_JsonObject(QuestionType type, string json)
    {
        using var document = JsonDocument.Parse(json);
        using var stringDocument = JsonDocument.Parse(JsonSerializer.Serialize(json));

        var fromElement = DefinitionResolver.Resolve(type, document.RootElement);
        var fromStringElement = DefinitionResolver.Resolve(type, stringDocument.RootElement);
        var fromString = DefinitionResolver.Resolve(type, json);

        fromElement.ShouldBe(json);
        fromStringElement.ShouldBe(json);
        fromString.ShouldBe(json);
        fromElement.ConvertDefinition(type)!.Required.ShouldBeTrue();
        fromStringElement.ConvertDefinition(type)!.Required.ShouldBeTrue();
        fromString.ConvertDefinition(type)!.Required.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Resolve_Should_Allow_YesNo_QuestionDto_To_Render(bool useJsonElement)
    {
        const string json = """{"yes_value":9223372036854775807,"no_value":-9223372036854775808,"required":true}""";
        using var document = JsonDocument.Parse(json);
        object input = useJsonElement ? document.RootElement : json;
        var question = new QuestionDto
        {
            Type = QuestionType.YesNo,
            Definition = DefinitionResolver.Resolve(QuestionType.YesNo, input)
        };

        question.GetYesValue().ShouldBe(long.MaxValue.ToString());
        question.GetNoValue().ShouldBe(long.MinValue.ToString());
        question.GetIsRequiredValue().ShouldBe(bool.TrueString);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resolve_Should_Preserve_Default_And_Typed_YesNo_Definitions(bool useTypedDefinition)
    {
        object? input = useTypedDefinition
            ? new QuestionYesNoDefinition { YesValue = 10, NoValue = -5, Required = true }
            : null;

        var definition = DefinitionResolver.Resolve(QuestionType.YesNo, input);
        var parsed = JsonSerializer.Deserialize<QuestionYesNoDefinition>(definition)!;

        parsed.YesValue.ShouldBe(useTypedDefinition ? 10L : 0L);
        parsed.NoValue.ShouldBe(useTypedDefinition ? -5L : 0L);
        parsed.Required.ShouldBe(useTypedDefinition);
    }
}
