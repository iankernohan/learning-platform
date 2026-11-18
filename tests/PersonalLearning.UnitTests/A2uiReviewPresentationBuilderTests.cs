using System.Text.Json;
using System.Text.Json.Nodes;
using PersonalLearning.Application.ReviewSessions;

public sealed class A2uiReviewPresentationBuilderTests
{
    [Fact]
    public void BuildEmitsAValidatedV10ReviewSurfaceWithBoundInputAndAllowlistedActions()
    {
        var message = A2uiReviewPresentationBuilder.Build(Presentation());

        Assert.True(A2uiReviewPresentationBuilder.IsValid(message));
        Assert.Equal("1.0", message.GetProperty("version").GetString());
        var createSurface = message.GetProperty("createSurface");
        Assert.Equal(A2uiReviewPresentationBuilder.CatalogId, createSurface.GetProperty("catalogId").GetString());
        Assert.Contains(
            createSurface.GetProperty("components").EnumerateArray(),
            component => component.GetProperty("component").GetString() == "TextField" &&
                         component.GetProperty("value").GetProperty("@path").GetString() == "/answer");
        Assert.Contains(
            createSurface.GetProperty("components").EnumerateArray(),
            component => component.TryGetProperty("action", out var action) &&
                         action.GetProperty("event").GetProperty("name").GetString() == "submitAnswer");

        var evaluated = A2uiReviewPresentationBuilder.Build(Presentation() with
        {
            Feedback = "Useful feedback.",
            SuggestedRating = "Good",
            Correctness = "Correct",
            Completeness = "Complete",
            ConceptualUnderstanding = "Misunderstood",
            Relevance = "Relevant",
            Misconceptions =
            [
                new A2uiReviewMisconception(
                    "The approved material says otherwise.",
                    "I thought the opposite.")
            ]
        });
        var evaluatedComponents = evaluated.GetProperty("createSurface").GetProperty("components");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.TryGetProperty("text", out var text) &&
                         text.GetString() ==
                         "Correctness: Correct · Completeness: Complete · " +
                         "Conceptual understanding: Misunderstood · Relevance: Relevant");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.TryGetProperty("text", out var text) &&
                         text.GetString() ==
                         "You wrote: “I thought the opposite.”.");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.TryGetProperty("text", out var text) &&
                         text.GetString() ==
                         "Approved-material correction: The approved material says otherwise.");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.TryGetProperty("text", out var text) &&
                         text.GetString() ==
                         "Suggested recall rating (advisory): Good");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.GetProperty("component").GetString() == "ChoicePicker" &&
                         component.GetProperty("value").GetProperty("@path").GetString() == "/rating");
        Assert.Contains(
            evaluatedComponents.EnumerateArray(),
            component => component.TryGetProperty("action", out var action) &&
                         action.GetProperty("event").GetProperty("name").GetString() == "confirmRating");
    }

    [Fact]
    public void ValidatorRejectsUnsupportedVersionsAndMessageProperties()
    {
        var wrongVersion = JsonNode.Parse(Message().GetRawText())!.AsObject();
        wrongVersion["version"] = "2.0";
        Assert.False(IsValid(wrongVersion));

        var extraProperty = JsonNode.Parse(Message().GetRawText())!.AsObject();
        extraProperty["arbitrary"] = true;
        Assert.False(IsValid(extraProperty));
    }

    [Fact]
    public void ValidatorRejectsUnsupportedComponentsAndComponentProperties()
    {
        var unsupportedComponent = JsonNode.Parse(Message().GetRawText())!.AsObject();
        FindComponent(unsupportedComponent, "question")["component"] = "Script";
        Assert.False(IsValid(unsupportedComponent));

        var unsupportedProperty = JsonNode.Parse(Message().GetRawText())!.AsObject();
        FindComponent(unsupportedProperty, "question")["style"] = "display:none";
        Assert.False(IsValid(unsupportedProperty));
    }

    [Fact]
    public void ValidatorRejectsUnsupportedActionsAndComponentReferences()
    {
        var unsupportedAction = JsonNode.Parse(Message().GetRawText())!.AsObject();
        FindComponent(unsupportedAction, "submitButton")["action"]!["event"]!["name"] = "runCode";
        Assert.False(IsValid(unsupportedAction));

        var unsupportedContext = JsonNode.Parse(Message().GetRawText())!.AsObject();
        FindComponent(unsupportedContext, "submitButton")["action"]!["event"]!["context"] =
            new JsonObject { ["sessionId"] = "forged" };
        Assert.False(IsValid(unsupportedContext));

        var missingChild = JsonNode.Parse(Message().GetRawText())!.AsObject();
        FindComponent(missingChild, "root")["child"] = "missing";
        Assert.False(IsValid(missingChild));
    }

    private static A2uiReviewPresentation Presentation() =>
        new(
            Guid.Parse("bec42c68-4e31-4cf5-8ac3-4f6689eef250"),
            "What does a neural network learn?",
            "Recall",
            1,
            0,
            1,
            null,
            null,
            null,
            null,
            [],
            [],
            [],
            "Good",
            "Correct",
            "Complete",
            "Demonstrated",
            "Relevant");

    private static JsonElement Message() => A2uiReviewPresentationBuilder.Build(Presentation());

    private static JsonNode FindComponent(JsonObject message, string id) =>
        message["createSurface"]!["components"]!
            .AsArray()
            .Single(component => component!["id"]!.GetValue<string>() == id)!;

    private static bool IsValid(JsonNode message) =>
        A2uiReviewPresentationBuilder.IsValid(JsonSerializer.SerializeToElement(message));
}
