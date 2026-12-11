using System.Text.Json;
using PersonalLearning.Application.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class WebPushReminderPayloadFormatterTests
{
    [Fact]
    public void FormatsPrivacySafeJsonPayloadWithCountsAndDeepLink()
    {
        var watermark = new DateTimeOffset(2026, 12, 6, 13, 30, 0, TimeSpan.Zero);
        var payload = WebPushReminderPayloadFormatter.Format(
            totalDueCount: 4,
            overdueCount: 2,
            topicCount: 3,
            reviewUrl: new Uri("https://app.example.test/?view=review"),
            dispatchDate: new DateOnly(2026, 12, 6),
            latestDueAt: watermark);

        Assert.Equal("4 items ready for recall", payload.Title);
        Assert.Equal("You have 4 items ready for recall (2 overdue). 3 topics due.", payload.Body);
        Assert.Equal("https://app.example.test/?view=review", payload.Url);
        Assert.Equal(4, payload.DueCount);
        Assert.Equal(2, payload.OverdueCount);
        Assert.Equal("recall-reminder-2026-12-06-20261206T133000Z", payload.Tag);

        using var doc = JsonDocument.Parse(payload.ToJson());
        Assert.Equal("4 items ready for recall", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal(4, doc.RootElement.GetProperty("dueCount").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("overdueCount").GetInt32());
        Assert.Equal("https://app.example.test/?view=review", doc.RootElement.GetProperty("url").GetString());
        Assert.Equal("recall-reminder-2026-12-06-20261206T133000Z", doc.RootElement.GetProperty("tag").GetString());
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

        Assert.Equal("1 item ready for recall", payload.Title);
        Assert.Equal("You have 1 item ready for recall. Tap to start your recall session.", payload.Body);
        Assert.Equal("https://app.example.test/?tab=review", payload.Url);
        Assert.Equal("recall-reminder-2026-12-06", payload.Tag);
    }

    [Fact]
    public void ProducesDistinctTagsForNewlyDueItemsLaterTheSameDay()
    {
        var morning = WebPushReminderPayloadFormatter.Format(
            totalDueCount: 1,
            overdueCount: 0,
            topicCount: 1,
            reviewUrl: new Uri("https://app.example.test/?tab=review"),
            dispatchDate: new DateOnly(2026, 12, 11),
            latestDueAt: new DateTimeOffset(2026, 12, 11, 8, 30, 0, TimeSpan.Zero));

        var afternoon = WebPushReminderPayloadFormatter.Format(
            totalDueCount: 2,
            overdueCount: 0,
            topicCount: 2,
            reviewUrl: new Uri("https://app.example.test/?tab=review"),
            dispatchDate: new DateOnly(2026, 12, 11),
            latestDueAt: new DateTimeOffset(2026, 12, 11, 16, 0, 0, TimeSpan.Zero));

        Assert.NotEqual(morning.Tag, afternoon.Tag);
        Assert.Equal("recall-reminder-2026-12-11-20261211T083000Z", morning.Tag);
        Assert.Equal("recall-reminder-2026-12-11-20261211T160000Z", afternoon.Tag);
    }
}
