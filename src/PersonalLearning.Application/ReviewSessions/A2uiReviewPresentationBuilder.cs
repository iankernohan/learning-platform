using System.Text.Json;
using System.Text.Json.Nodes;

namespace PersonalLearning.Application.ReviewSessions;

public sealed record A2uiReviewPresentation(
    Guid SessionId,
    string? Prompt,
    string? ExerciseType,
    int? CurrentItemNumber,
    int CompletedItems,
    int TotalItems,
    string? Answer,
    string? FollowUpAnswer,
    string? FollowUpQuestion,
    string? Feedback,
    IReadOnlyList<string> EvidenceUsed,
    IReadOnlyList<string> Omissions,
    IReadOnlyList<A2uiReviewMisconception> Misconceptions,
    string? SuggestedRating,
    string? Correctness,
    string? Completeness,
    string? ConceptualUnderstanding,
    string? Relevance);

public sealed record A2uiReviewMisconception(string Description, string? LearnerAnswerQuote);

public static class A2uiReviewPresentationBuilder
{
    public const string ProtocolVersion = "1.0";
    public const string CatalogId = "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json";

    private static readonly string[] Ratings = ["Again", "Hard", "Good", "Easy"];
    private static readonly string[] MessageProperties = ["version", "createSurface"];
    private static readonly string[] SurfaceProperties = ["surfaceId", "catalogId", "components", "dataModel"];
    private static readonly string[] DataModelProperties = ["answer", "rating"];
    private static readonly string[] EventProperties = ["name"];

    public static JsonElement Build(A2uiReviewPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);

        var components = new JsonArray();
        var columnChildren = new JsonArray();
        var answer = presentation.Answer ?? string.Empty;
        components.Add(new JsonObject
        {
            ["id"] = "root",
            ["component"] = "Card",
            ["child"] = "reviewLayout"
        });
        components.Add(new JsonObject
        {
            ["id"] = "reviewLayout",
            ["component"] = "Column",
            ["children"] = columnChildren
        });

        AddText("progress",
            $"{presentation.CompletedItems} of {presentation.TotalItems} items complete");
        columnChildren.Add("progress");

        if (presentation.Prompt is null)
        {
            AddText("complete", "Review session complete. No due items remain.");
            columnChildren.Add("complete");
        }
        else
        {
            AddText("questionNumber",
                $"Question {presentation.CurrentItemNumber} · {presentation.ExerciseType}");
            AddText("question", presentation.Prompt);
            columnChildren.Add("questionNumber");
            columnChildren.Add("question");

            var awaitingFollowUp =
                presentation.FollowUpQuestion is not null && presentation.FollowUpAnswer is null;
            if (awaitingFollowUp)
            {
                AddText("followUpQuestion", presentation.FollowUpQuestion!);
                columnChildren.Add("followUpQuestion");
            }

            if (presentation.Feedback is not null)
            {
                AddText("feedback", presentation.Feedback);
                columnChildren.Add("feedback");
                if (presentation.EvidenceUsed.Count > 0)
                {
                    AddText("evidenceUsed", $"Grounded in: {string.Join(" · ", presentation.EvidenceUsed)}");
                    columnChildren.Add("evidenceUsed");
                }

                if (presentation.Correctness is not null &&
                    presentation.Completeness is not null &&
                    presentation.ConceptualUnderstanding is not null &&
                    presentation.Relevance is not null)
                {
                    AddText(
                        "evaluationDimensions",
                        $"Correctness: {presentation.Correctness} · Completeness: {presentation.Completeness} · " +
                        $"Conceptual understanding: {presentation.ConceptualUnderstanding} · " +
                        $"Relevance: {presentation.Relevance}");
                    columnChildren.Add("evaluationDimensions");
                }

                AddFindings("omission", "Omission: ", presentation.Omissions);
                AddMisconceptions(presentation.Misconceptions);
            }

            if (presentation.Feedback is null || awaitingFollowUp)
            {
                var inputAnswer = awaitingFollowUp
                    ? presentation.FollowUpAnswer
                    : presentation.Answer;
                components.Add(new JsonObject
                {
                    ["id"] = "answerInput",
                    ["component"] = "TextField",
                    ["label"] = awaitingFollowUp ? "Follow-up answer" : "Your answer",
                    ["value"] = new JsonObject { ["@path"] = "/answer" },
                    ["variant"] = "longText"
                });
                columnChildren.Add("answerInput");
                AddButton("submitButton", "submitLabel",
                    awaitingFollowUp ? "Submit follow-up" : "Submit answer",
                    "submitAnswer");
                columnChildren.Add("submitButton");
                answer = inputAnswer ?? string.Empty;
            }
            else
            {
                AddText("suggestedRating", $"Suggested recall rating (advisory): {presentation.SuggestedRating}");
                columnChildren.Add("suggestedRating");
                components.Add(new JsonObject
                {
                    ["id"] = "ratingPicker",
                    ["component"] = "ChoicePicker",
                    ["label"] = "Confirm or change your recall rating",
                    ["variant"] = "mutuallyExclusive",
                    ["options"] = new JsonArray(Ratings
                        .Select(rating => (JsonNode)new JsonObject
                        {
                            ["label"] = rating,
                            ["value"] = rating
                        })
                        .ToArray()),
                    ["value"] = new JsonObject { ["@path"] = "/rating" }
                });
                columnChildren.Add("ratingPicker");
                AddButton("confirmButton", "confirmLabel", "Confirm rating", "confirmRating");
                columnChildren.Add("confirmButton");
            }
        }

        var message = new JsonObject
        {
            ["version"] = ProtocolVersion,
            ["createSurface"] = new JsonObject
            {
                ["surfaceId"] = $"review-{presentation.SessionId:N}",
                ["catalogId"] = CatalogId,
                ["components"] = components,
                ["dataModel"] = new JsonObject
                {
                    ["answer"] = answer,
                    ["rating"] = new JsonArray(
                        presentation.SuggestedRating is { } rating && Ratings.Contains(rating)
                            ? JsonValue.Create(rating)
                            : JsonValue.Create("Good"))
                }
            }
        };
        var result = JsonSerializer.SerializeToElement(message);
        if (!IsValid(result))
        {
            throw new InvalidOperationException("The generated A2UI review presentation is invalid.");
        }

        return result;

        void AddText(string id, string text)
        {
            components.Add(new JsonObject
            {
                ["id"] = id,
                ["component"] = "Text",
                ["text"] = text
            });
        }

        void AddFindings(string idPrefix, string label, IReadOnlyList<string> findings)
        {
            for (var index = 0; index < findings.Count; index++)
            {
                var id = $"{idPrefix}{index}";
                AddText(id, label + findings[index]);
                columnChildren.Add(id);
            }
        }

        void AddMisconceptions(IReadOnlyList<A2uiReviewMisconception> findings)
        {
            for (var index = 0; index < findings.Count; index++)
            {
                var finding = findings[index];
                if (finding.LearnerAnswerQuote is not null)
                {
                    var quoteId = $"misconceptionQuote{index}";
                    AddText(quoteId, $"You wrote: “{finding.LearnerAnswerQuote}”.");
                    columnChildren.Add(quoteId);
                }

                var findingId = $"misconception{index}";
                AddText(findingId, $"Approved-material correction: {finding.Description}");
                columnChildren.Add(findingId);
            }
        }

        void AddButton(string id, string labelId, string label, string action)
        {
            AddText(labelId, label);
            components.Add(new JsonObject
            {
                ["id"] = id,
                ["component"] = "Button",
                ["child"] = labelId,
                ["variant"] = "primary",
                ["action"] = new JsonObject
                {
                    ["event"] = new JsonObject { ["name"] = action }
                }
            });
        }
    }

    public static bool IsValid(JsonElement message)
    {
        if (!HasOnlyProperties(message, MessageProperties) ||
            !TryGetString(message, "version", out var version) ||
            version != ProtocolVersion ||
            !message.TryGetProperty("createSurface", out var surface) ||
            !HasOnlyProperties(surface, SurfaceProperties) ||
            !TryGetString(surface, "surfaceId", out var surfaceId) ||
            string.IsNullOrWhiteSpace(surfaceId) ||
            surfaceId.Length > 128 ||
            !TryGetString(surface, "catalogId", out var catalogId) ||
            catalogId != CatalogId ||
            !surface.TryGetProperty("components", out var components) ||
            components.ValueKind != JsonValueKind.Array ||
            components.GetArrayLength() is < 1 or > 64 ||
            !surface.TryGetProperty("dataModel", out var dataModel) ||
            !HasOnlyProperties(dataModel, DataModelProperties) ||
            !TryGetString(dataModel, "answer", out var answer) ||
            answer.Length > 10_000 ||
            !dataModel.TryGetProperty("rating", out var rating) ||
            !IsRatingList(rating))
        {
            return false;
        }

        var nodes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var component in components.EnumerateArray())
        {
            if (!TryGetString(component, "id", out var id) ||
                string.IsNullOrWhiteSpace(id) ||
                id.Length > 64 ||
                !TryGetString(component, "component", out var componentName) ||
                !IsAllowedComponent(component, componentName) ||
                !nodes.TryAdd(id, component))
            {
                return false;
            }
        }

        if (!nodes.TryGetValue("root", out var root) ||
            !TryGetString(root, "component", out var rootType) ||
            rootType != "Card")
        {
            return false;
        }

        var childCounts = nodes.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        foreach (var component in nodes.Values)
        {
            foreach (var child in GetChildren(component))
            {
                if (!childCounts.TryGetValue(child, out var count))
                {
                    return false;
                }

                childCounts[child] = count + 1;
            }
        }

        if (childCounts.Any(entry => entry.Value != (entry.Key == "root" ? 0 : 1)))
        {
            return false;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        return IsTree("root") && visited.Count == nodes.Count;

        bool IsTree(string id)
        {
            if (!visited.Add(id))
            {
                return false;
            }

            var component = nodes[id];
            return GetChildren(component).All(IsTree) && visited.Count <= nodes.Count;
        }
    }

    private static bool IsAllowedComponent(JsonElement component, string name)
    {
        switch (name)
        {
            case "Card":
                return HasOnlyProperties(component, "id", "component", "child") &&
                       TryGetString(component, "child", out _);
            case "Column":
                return HasOnlyProperties(component, "id", "component", "children") &&
                       component.TryGetProperty("children", out var children) &&
                       children.ValueKind == JsonValueKind.Array &&
                       children.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String);
            case "Text":
                return HasOnlyProperties(component, "id", "component", "text", "variant") &&
                       TryGetString(component, "text", out var text) &&
                       text.Length <= 50_000 &&
                       (!component.TryGetProperty("variant", out var textVariant) ||
                        textVariant.ValueKind == JsonValueKind.String &&
                        textVariant.GetString() is "body" or "caption");
            case "TextField":
                return HasOnlyProperties(component, "id", "component", "label", "value", "variant") &&
                       TryGetString(component, "label", out _) &&
                       IsBinding(component, "value", "/answer") &&
                       TryGetString(component, "variant", out var inputVariant) &&
                       inputVariant == "longText";
            case "ChoicePicker":
                return HasOnlyProperties(
                           component,
                           "id", "component", "label", "variant", "options", "value") &&
                       TryGetString(component, "label", out _) &&
                       TryGetString(component, "variant", out var choiceVariant) &&
                       choiceVariant == "mutuallyExclusive" &&
                       IsBinding(component, "value", "/rating") &&
                       IsRatingOptions(component);
            case "Button":
                return HasOnlyProperties(component, "id", "component", "child", "variant", "action") &&
                       TryGetString(component, "child", out _) &&
                       TryGetString(component, "variant", out var buttonVariant) &&
                       buttonVariant == "primary" &&
                       IsAllowedAction(component);
            default:
                return false;
        }
    }

    private static bool IsAllowedAction(JsonElement component)
    {
        if (!component.TryGetProperty("action", out var action) ||
            !HasOnlyProperties(action, "event") ||
            !action.TryGetProperty("event", out var actionEvent) ||
            !HasOnlyProperties(actionEvent, EventProperties) ||
            !TryGetString(actionEvent, "name", out var name))
        {
            return false;
        }

        return name is "submitAnswer" or "confirmRating";
    }

    private static bool IsRatingOptions(JsonElement component)
    {
        if (!component.TryGetProperty("options", out var options) ||
            options.ValueKind != JsonValueKind.Array ||
            options.GetArrayLength() != Ratings.Length)
        {
            return false;
        }

        var values = new List<string>();
        foreach (var option in options.EnumerateArray())
        {
            if (!HasOnlyProperties(option, "label", "value") ||
                !TryGetString(option, "label", out var label) ||
                !TryGetString(option, "value", out var value) ||
                label != value ||
                !Ratings.Contains(value))
            {
                return false;
            }

            values.Add(value);
        }

        return values.SequenceEqual(Ratings);
    }

    private static bool IsBinding(JsonElement component, string property, string path) =>
        component.TryGetProperty(property, out var binding) &&
        HasOnlyProperties(binding, "@path") &&
        TryGetString(binding, "@path", out var actualPath) &&
        actualPath == path;

    private static bool IsRatingList(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array &&
        value.GetArrayLength() == 1 &&
        value[0].ValueKind == JsonValueKind.String &&
        Ratings.Contains(value[0].GetString()!);

    private static IEnumerable<string> GetChildren(JsonElement component)
    {
        var componentName = component.GetProperty("component").GetString();
        if (componentName is "Card" or "Button")
        {
            yield return component.GetProperty("child").GetString()!;
        }
        else if (componentName == "Column")
        {
            foreach (var child in component.GetProperty("children").EnumerateArray())
            {
                yield return child.GetString()!;
            }
        }
    }

    private static bool TryGetString(JsonElement element, string property, out string value)
    {
        value = string.Empty;
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var propertyValue) ||
            propertyValue.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = propertyValue.GetString()!;
        return true;
    }

    private static bool HasOnlyProperties(JsonElement element, params string[] allowedProperties)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var properties = element.EnumerateObject().Select(property => property.Name).ToArray();
        return properties.Distinct(StringComparer.Ordinal).Count() == properties.Length &&
               properties.All(allowedProperties.Contains);
    }
}
