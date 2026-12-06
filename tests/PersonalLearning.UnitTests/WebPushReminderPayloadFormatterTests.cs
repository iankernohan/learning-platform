using System.Text.Json;
using PersonalLearning.Application.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class WebPushReminderPayloadFormatterTests
{
    [Fact]
    public void FormatsPrivacySafeJsonPayloadWithCountsAndDeepLink()
    {
        var payload = WebPushReminderPayloadFormatter.Format(
            totalDueCount: 4,
            overdueCount: 2,
            topicCount: 3,
            reviewUrl: new Uri("https://app.example.test/?view=review"),
            dispatchDate: new DateOnly(2026, 12, 6));

        Assert.Equal("4 reviews due", payload.Title);
        Assert.Equal("You have 4 reviews due (2 overdue). 3 topics ready for review.", payload.Body);
        Assert.Equal("https://app.example.test/?view=review", payload.Url);
        Assert.Equal(4, payload.DueCount);
        Assert.Equal(2, payload.OverdueCount);
        Assert.Equal("review-reminder-2026-12-06", payload.Tag);

        using var doc = JsonDocument.Parse(payload.ToJson());
        Assert.Equal("4 reviews due", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal(4, doc.RootElement.GetProperty("dueCount").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("overdueCount").GetInt32());
        Assert.Equal("https://app.example.test/?view=review", doc.RootElement.GetProperty("url").GetString());
        Assert.Equal("review-reminder-2026-12-06", doc.RootElement.GetProperty("tag").GetString());
    }

    [Fact]
    public void AppendsTabReviewWhenUrlHasNoTabOrViewQuery()
    {
        var payload = WebPushReminderPayloadFormatter.Format(
            totalDueCount: 1,
            overdueCount: 0,
            topicCount: 0,
            reviewUrl: new Uri("https://app.example.test/"),
            dispatchDate: new DateOnly(2026, 12, 6));

        Assert.Equal("1 review due", payload.Title);
        Assert.Equal("You have 1 review due. Tap to start your review session.", payload.Body);
        Assert.Equal("https://app.example.test/?tab=review", payload.Url);
    }
}
