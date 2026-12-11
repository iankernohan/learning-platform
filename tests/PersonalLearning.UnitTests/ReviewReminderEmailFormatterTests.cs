using PersonalLearning.Application.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class ReviewReminderEmailFormatterTests
{
    [Fact]
    public void FormatsRecallReadinessCopyWithoutDailyDigestFramingOrRawContent()
    {
        var message = new ReviewReminderMessage(
            RecipientEmail: "learner@example.test",
            TotalDueCount: 3,
            OverdueCount: 1,
            TopTopics:
            [
                new ReviewReminderDigestTopic("Spaced Repetition", "Cognitive Science", "Memory", 2, 1),
                new ReviewReminderDigestTopic("Active Recall", null, null, 1, 0)
            ],
            ReviewUrl: new Uri("https://app.example.test/?tab=review"));

        var formatted = ReviewReminderEmailFormatter.Format(message);

        Assert.Equal("Personal Learning: 3 items ready for recall (1 overdue)", formatted.Subject);
        Assert.Contains("You have 3 items ready for recall (1 overdue).", formatted.PlainTextBody);
        Assert.Contains("Topics ready for recall:", formatted.PlainTextBody);
        Assert.Contains("- Spaced Repetition (2 due, 1 overdue) — Cognitive Science / Memory", formatted.PlainTextBody);
        Assert.Contains("- Active Recall (1 due)", formatted.PlainTextBody);
        Assert.Contains("Start your recall session: https://app.example.test/?tab=review", formatted.PlainTextBody);
        Assert.DoesNotContain("daily email reminders", formatted.PlainTextBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("digest", formatted.PlainTextBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FormatsSingularItemAndSanitizesNewlinesInTopicMetadata()
    {
        var message = new ReviewReminderMessage(
            RecipientEmail: "learner@example.test",
            TotalDueCount: 1,
            OverdueCount: 0,
            TopTopics:
            [
                new ReviewReminderDigestTopic("FSRS\r\nAlgorithm", "Learning\nScience", "Scheduling\r", 1, 0)
            ],
            ReviewUrl: new Uri("https://app.example.test/?tab=review"));

        var formatted = ReviewReminderEmailFormatter.Format(message);

        Assert.Equal("Personal Learning: 1 item ready for recall", formatted.Subject);
        Assert.Contains("You have 1 item ready for recall.", formatted.PlainTextBody);
        Assert.Contains("- FSRS  Algorithm (1 due) — Learning Science / Scheduling", formatted.PlainTextBody);
    }
}
