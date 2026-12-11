using System.Text.Json;
using System.Text.Json.Serialization;

namespace PersonalLearning.Application.Notifications;

public sealed record WebPushReminderPayload(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("dueCount")] int DueCount,
    [property: JsonPropertyName("overdueCount")] int OverdueCount,
    [property: JsonPropertyName("tag")] string Tag)
{
    public string ToJson() => JsonSerializer.Serialize(this);
}

public static class WebPushReminderPayloadFormatter
{
    public static WebPushReminderPayload Format(
        int totalDueCount,
        int overdueCount,
        int topicCount,
        Uri reviewUrl,
        DateOnly dispatchDate,
        DateTimeOffset? latestDueAt = null)
    {
        ArgumentNullException.ThrowIfNull(reviewUrl);
        if (totalDueCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalDueCount));
        }

        if (overdueCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(overdueCount));
        }

        if (topicCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(topicCount));
        }

        var itemWord = totalDueCount == 1 ? "item" : "items";
        var title = $"{totalDueCount} {itemWord} ready for recall";

        var body = BuildBody(totalDueCount, overdueCount, topicCount, itemWord);
        var url = BuildDeepLinkUrl(reviewUrl).ToString();
        var tag = latestDueAt is { } watermark
            ? $"recall-reminder-{dispatchDate:yyyy-MM-dd}-{watermark.ToUniversalTime():yyyyMMddTHHmmssZ}"
            : $"recall-reminder-{dispatchDate:yyyy-MM-dd}";

        return new WebPushReminderPayload(
            title,
            body,
            url,
            totalDueCount,
            overdueCount,
            tag);
    }

    private static string BuildBody(int totalDueCount, int overdueCount, int topicCount, string itemWord)
    {
        var baseText = overdueCount > 0
            ? $"You have {totalDueCount} {itemWord} ready for recall ({overdueCount} overdue)."
            : $"You have {totalDueCount} {itemWord} ready for recall.";

        if (topicCount > 0)
        {
            var topicWord = topicCount == 1 ? "topic" : "topics";
            return $"{baseText} {topicCount} {topicWord} due.";
        }

        return $"{baseText} Tap to start your recall session.";
    }

    private static Uri BuildDeepLinkUrl(Uri reviewUrl)
    {
        var builder = new UriBuilder(reviewUrl);
        var query = builder.Query.TrimStart('?');
        if (string.IsNullOrEmpty(query))
        {
            builder.Query = "tab=review";
        }
        else if (!query.Contains("tab=", StringComparison.OrdinalIgnoreCase) &&
                 !query.Contains("view=", StringComparison.OrdinalIgnoreCase))
        {
            builder.Query = $"{query}&tab=review";
        }

        return builder.Uri;
    }
}
