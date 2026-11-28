using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProviderBenchmark;

public sealed record AnthropicStrippedConstraint(
    string JsonPath,
    string Keyword,
    string RemovedValue);

public sealed record AnthropicAdaptedSchema(
    JsonElement Schema,
    IReadOnlyList<AnthropicStrippedConstraint> StrippedConstraints);

public static class AnthropicBenchmarkSchemaAdapter
{
    public const string EnvelopeMode = "anthropic-option-a-bounds-stripped";
    public const int MaximumOptionalParameters = 24;
    public const int MaximumUnionParameters = 16;

    private static readonly HashSet<string> AlwaysStrippedBoundKeywords = new(StringComparer.Ordinal)
    {
        "minimum",
        "maximum",
        "exclusiveMinimum",
        "exclusiveMaximum",
        "multipleOf",
        "minLength",
        "maxLength",
        "maxItems"
    };

    private static readonly HashSet<string> SupportedBasicTypes = new(StringComparer.Ordinal)
    {
        "object",
        "array",
        "string",
        "integer",
        "number",
        "boolean",
        "null"
    };

    private static readonly HashSet<string> SupportedStringFormats = new(StringComparer.Ordinal)
    {
        "date-time",
        "time",
        "date",
        "duration",
        "email",
        "hostname",
        "uri",
        "ipv4",
        "ipv6",
        "uuid"
    };

    public static AnthropicAdaptedSchema Adapt(JsonElement canonicalSchema)
    {
        if (canonicalSchema.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Canonical structured-output schema must be a JSON object.");
        }

        var stripped = new List<AnthropicStrippedConstraint>();
        var optionalParameterCount = 0;
        var unionParameterCount = 0;
        var rootNode = AdaptSchemaObject(
            canonicalSchema,
            "$",
            stripped,
            ref optionalParameterCount,
            ref unionParameterCount);

        if (optionalParameterCount > MaximumOptionalParameters)
        {
            throw new InvalidOperationException(
                $"Anthropic structured-output schema exceeds the {MaximumOptionalParameters} optional-parameter limit.");
        }

        if (unionParameterCount > MaximumUnionParameters)
        {
            throw new InvalidOperationException(
                $"Anthropic structured-output schema exceeds the {MaximumUnionParameters} union-parameter limit.");
        }

        var element = JsonSerializer.SerializeToElement(rootNode);
        return new AnthropicAdaptedSchema(element, stripped);
    }

    private static JsonObject AdaptSchemaObject(
        JsonElement schemaElement,
        string path,
        List<AnthropicStrippedConstraint> stripped,
        ref int optionalParameterCount,
        ref int unionParameterCount)
    {
        if (schemaElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"Schema node at '{path}' must be a JSON object.");
        }

        var result = new JsonObject();
        var hasType = false;
        var hasProperties = false;
        var hasAnyOf = false;
        var requiresAdditionalPropertiesFalse = false;
        var requiredNames = new HashSet<string>(StringComparer.Ordinal);
        JsonElement? propertiesElement = null;
        var hasAdditionalPropertiesFalse = false;

        foreach (var property in schemaElement.EnumerateObject())
        {
            var name = property.Name;
            var value = property.Value;
            var childPath = $"{path}.{name}";

            if (AlwaysStrippedBoundKeywords.Contains(name))
            {
                stripped.Add(new AnthropicStrippedConstraint(childPath, name, value.GetRawText()));
                continue;
            }

            if (string.Equals(name, "minItems", StringComparison.Ordinal))
            {
                if (value.ValueKind == JsonValueKind.Number &&
                    value.TryGetInt32(out var minItems) &&
                    minItems is 0 or 1)
                {
                    result[name] = minItems;
                }
                else
                {
                    stripped.Add(new AnthropicStrippedConstraint(childPath, name, value.GetRawText()));
                }

                continue;
            }

            switch (name)
            {
                case "$ref":
                    if (value.ValueKind != JsonValueKind.String ||
                        value.GetString() is not { } reference ||
                        (!reference.StartsWith("#/", StringComparison.Ordinal) &&
                         !string.Equals(reference, "#", StringComparison.Ordinal)))
                    {
                        throw new InvalidOperationException(
                            $"Anthropic structured-output schema only supports local $ref pointers at '{childPath}'.");
                    }

                    result[name] = reference;
                    break;

                case "$defs":
                case "definitions":
                    if (value.ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidOperationException($"Schema {name} at '{childPath}' must be an object.");
                    }

                    var adaptedDefinitions = new JsonObject();
                    foreach (var definition in value.EnumerateObject())
                    {
                        adaptedDefinitions[definition.Name] = AdaptSchemaObject(
                            definition.Value,
                            $"{childPath}.{definition.Name}",
                            stripped,
                            ref optionalParameterCount,
                            ref unionParameterCount);
                    }

                    result[name] = adaptedDefinitions;
                    break;

                case "type":
                    hasType = true;
                    if (value.ValueKind == JsonValueKind.String)
                    {
                        var explicitType = value.GetString();
                        if (explicitType is null || !SupportedBasicTypes.Contains(explicitType))
                        {
                            throw new InvalidOperationException($"Unsupported type '{explicitType}' at '{childPath}'.");
                        }

                        if (string.Equals(explicitType, "object", StringComparison.Ordinal))
                        {
                            requiresAdditionalPropertiesFalse = true;
                        }

                        result[name] = explicitType;
                    }
                    else if (value.ValueKind == JsonValueKind.Array)
                    {
                        unionParameterCount++;
                        var types = new JsonArray();
                        var seenTypes = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var item in value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String ||
                                item.GetString() is not { } typeName ||
                                !SupportedBasicTypes.Contains(typeName) ||
                                !seenTypes.Add(typeName))
                            {
                                throw new InvalidOperationException(
                                    $"Invalid type array element at '{childPath}'.");
                            }

                            if (string.Equals(typeName, "object", StringComparison.Ordinal))
                            {
                                requiresAdditionalPropertiesFalse = true;
                            }

                            types.Add(typeName);
                        }

                        if (types.Count == 0)
                        {
                            throw new InvalidOperationException($"Type array at '{childPath}' cannot be empty.");
                        }

                        result[name] = types;
                    }
                    else
                    {
                        throw new InvalidOperationException($"Unsupported type value at '{childPath}'.");
                    }

                    break;

                case "enum":
                    if (value.ValueKind != JsonValueKind.Array)
                    {
                        throw new InvalidOperationException($"Schema enum at '{childPath}' must be an array.");
                    }

                    var enumArray = new JsonArray();
                    foreach (var item in value.EnumerateArray())
                    {
                        if (!IsPrimitiveJsonValue(item.ValueKind))
                        {
                            throw new InvalidOperationException(
                                $"Anthropic structured-output schema does not support complex types in enum at '{childPath}'.");
                        }

                        enumArray.Add(JsonNode.Parse(item.GetRawText()));
                    }

                    if (enumArray.Count == 0)
                    {
                        throw new InvalidOperationException($"Schema enum at '{childPath}' cannot be empty.");
                    }

                    result[name] = enumArray;
                    break;

                case "const":
                    if (!IsPrimitiveJsonValue(value.ValueKind))
                    {
                        throw new InvalidOperationException(
                            $"Anthropic structured-output schema does not support complex types in const at '{childPath}'.");
                    }

                    result[name] = JsonNode.Parse(value.GetRawText());
                    break;

                case "format":
                    if (value.ValueKind != JsonValueKind.String ||
                        value.GetString() is not { } format ||
                        !SupportedStringFormats.Contains(format))
                    {
                        throw new InvalidOperationException(
                            $"Anthropic structured-output schema does not support string format at '{childPath}'.");
                    }

                    result[name] = format;
                    break;

                case "pattern":
                case "title":
                case "description":
                    if (value.ValueKind != JsonValueKind.String)
                    {
                        throw new InvalidOperationException($"Schema {name} at '{childPath}' must be a string.");
                    }

                    result[name] = value.GetString();
                    break;

                case "default":
                    result[name] = JsonNode.Parse(value.GetRawText());
                    break;

                case "additionalProperties":
                    if (value.ValueKind != JsonValueKind.False)
                    {
                        throw new InvalidOperationException(
                            $"Anthropic structured-output schema requires additionalProperties: false at '{childPath}'.");
                    }

                    hasAdditionalPropertiesFalse = true;
                    result[name] = false;
                    break;

                case "properties":
                    if (value.ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidOperationException($"Schema properties at '{childPath}' must be an object.");
                    }

                    hasProperties = true;
                    requiresAdditionalPropertiesFalse = true;
                    propertiesElement = value;
                    var adaptedProperties = new JsonObject();
                    foreach (var prop in value.EnumerateObject())
                    {
                        adaptedProperties[prop.Name] = AdaptSchemaObject(
                            prop.Value,
                            $"{childPath}.{prop.Name}",
                            stripped,
                            ref optionalParameterCount,
                            ref unionParameterCount);
                    }

                    result[name] = adaptedProperties;
                    break;

                case "required":
                    if (value.ValueKind != JsonValueKind.Array)
                    {
                        throw new InvalidOperationException($"Schema required at '{childPath}' must be an array.");
                    }

                    var requiredArray = new JsonArray();
                    foreach (var item in value.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String ||
                            item.GetString() is not { } requiredName ||
                            !requiredNames.Add(requiredName))
                        {
                            throw new InvalidOperationException($"Invalid required property name at '{childPath}'.");
                        }

                        requiredArray.Add(requiredName);
                    }

                    result[name] = requiredArray;
                    break;

                case "items":
                    result[name] = AdaptSchemaObject(
                        value,
                        childPath,
                        stripped,
                        ref optionalParameterCount,
                        ref unionParameterCount);
                    break;

                case "anyOf":
                case "allOf":
                    if (name == "anyOf")
                    {
                        hasAnyOf = true;
                        unionParameterCount++;
                    }

                    if (value.ValueKind != JsonValueKind.Array)
                    {
                        throw new InvalidOperationException($"Schema {name} at '{childPath}' must be an array.");
                    }

                    var branchArray = new JsonArray();
                    var branchIndex = 0;
                    foreach (var branch in value.EnumerateArray())
                    {
                        branchArray.Add(AdaptSchemaObject(
                            branch,
                            $"{childPath}[{branchIndex++}]",
                            stripped,
                            ref optionalParameterCount,
                            ref unionParameterCount));
                    }

                    if (branchArray.Count == 0)
                    {
                        throw new InvalidOperationException($"Schema {name} at '{childPath}' cannot be empty.");
                    }

                    result[name] = branchArray;
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Anthropic structured-output schema does not allow unsupported or unrecognized keyword '{name}' at '{childPath}'.");
            }
        }

        if (hasAnyOf && (hasType || hasProperties))
        {
            throw new InvalidOperationException(
                $"Anthropic structured-output schema does not allow anyOf alongside type or properties at '{path}'.");
        }

        if (requiresAdditionalPropertiesFalse && !hasAdditionalPropertiesFalse)
        {
            throw new InvalidOperationException(
                $"Anthropic structured-output schema requires additionalProperties: false on object at '{path}'.");
        }

        if (propertiesElement is { } props)
        {
            foreach (var prop in props.EnumerateObject())
            {
                if (!requiredNames.Contains(prop.Name))
                {
                    optionalParameterCount++;
                }
            }
        }

        return result;
    }

    private static bool IsPrimitiveJsonValue(JsonValueKind kind) =>
        kind is JsonValueKind.String
            or JsonValueKind.Number
            or JsonValueKind.True
            or JsonValueKind.False
            or JsonValueKind.Null;
}
