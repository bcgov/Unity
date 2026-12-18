using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Unity.Flex.Worksheets;

namespace Unity.GrantManager.GrantApplications.ProjectInfoWorksheetBackfill;

/// <summary>
/// Pure mapping rules for the core Project Info fields → "projectinfo-v1" worksheet backfill.
/// Core values were copied verbatim from CHEFS, so besides the canonical keys (YES, FORESTRY,
/// MASS_TIMBER, ...) they may hold option labels ("Non-Forestry", "Primary processing").
/// Select lists are therefore matched against the worksheet field's own option keys and labels,
/// compared case-insensitively with punctuation and spaces ignored.
/// </summary>
internal static class ProjectInfoWorksheetValueMapper
{
    public const string AcquisitionKey = "acquisition";
    public const string ForestryKey = "forestry";
    public const string ForestryFocusKey = "forestryFocus";

    public static readonly IReadOnlyList<string> FieldKeys = [AcquisitionKey, ForestryKey, ForestryFocusKey];

    private const string PleaseChooseKey = "PleaseChoose";

    private static readonly HashSet<string> YesValues = new(StringComparer.OrdinalIgnoreCase) { "yes", "y", "true", "1" };
    private static readonly HashSet<string> NoValues = new(StringComparer.OrdinalIgnoreCase) { "no", "n", "false", "0" };

    /// <summary>
    /// Maps a core value to the value to store in the worksheet field.
    /// Returns false, with a reason, when the value is non-empty but cannot be mapped.
    /// </summary>
    public static bool TryMap(CustomFieldType fieldType, string? fieldDefinition, string coreValue,
        out string worksheetValue, out string reason)
    {
        worksheetValue = string.Empty;
        reason = string.Empty;
        var trimmed = coreValue.Trim();

        switch (fieldType)
        {
            case CustomFieldType.YesNo:
                if (YesValues.Contains(trimmed))
                {
                    worksheetValue = "Yes";
                    return true;
                }
                if (NoValues.Contains(trimmed))
                {
                    worksheetValue = "No";
                    return true;
                }
                reason = "Not a Yes/No value";
                return false;

            case CustomFieldType.SelectList:
                var normalized = Normalize(trimmed);
                var match = ParseSelectListOptions(fieldDefinition)
                    .FirstOrDefault(o => Normalize(o.Key) == normalized || Normalize(o.Value) == normalized);
                if (match.Key != null)
                {
                    worksheetValue = match.Key;
                    return true;
                }
                reason = "Matches no option of the worksheet field";
                return false;

            default:
                reason = $"Unsupported worksheet field type {fieldType}";
                return false;
        }
    }

    /// <summary>
    /// True when a stored CustomFieldValue holds no real answer: missing, null, blank or the
    /// select list "Please choose..." placeholder.
    /// </summary>
    public static bool IsEmptyWorksheetValue(string? currentValueJson)
    {
        if (string.IsNullOrWhiteSpace(currentValueJson))
        {
            return true;
        }

        JsonNode? value;
        try
        {
            value = JsonNode.Parse(currentValueJson)?["value"];
        }
        catch (JsonException)
        {
            return true;
        }

        if (value == null)
        {
            return true;
        }

        var text = value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
        return string.IsNullOrWhiteSpace(text)
            || text.Equals(PleaseChooseKey, StringComparison.OrdinalIgnoreCase)
            || text.Equals("Please choose...", StringComparison.OrdinalIgnoreCase);
    }

    internal static List<KeyValuePair<string, string>> ParseSelectListOptions(string? definition)
    {
        var options = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrWhiteSpace(definition))
        {
            return options;
        }

        try
        {
            if (JsonNode.Parse(definition)?["options"] is not JsonArray array)
            {
                return options;
            }

            foreach (var option in array)
            {
                var key = option?["key"]?.GetValue<string>();
                var value = option?["value"]?.GetValue<string>() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(key) && !key.Equals(PleaseChooseKey, StringComparison.OrdinalIgnoreCase))
                {
                    options.Add(new KeyValuePair<string, string>(key, value));
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // Malformed definition: no options, so every value is reported as unmapped.
        }

        return options;
    }

    private static string Normalize(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
