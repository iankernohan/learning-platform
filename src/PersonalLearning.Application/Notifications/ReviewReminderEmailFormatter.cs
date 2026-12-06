using System.Text;

namespace PersonalLearning.Application.Notifications;

public sealed record FormattedReviewReminderEmail(string Subject, string PlainTextBody);

public static class ReviewReminderEmailFormatter
{
    public static FormattedReviewReminderEmail Format(ReviewReminderMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var dueWord = message.TotalDueCount == 1 ? "review" : "reviews";
        var subject = message.OverdueCount > 0
            ? $"Personal Learning: {message.TotalDueCount} {dueWord} due ({message.OverdueCount} overdue)"
            : $"Personal Learning: {message.TotalDueCount} {dueWord} due";

        var body = new StringBuilder();
        body.Append("You have ")
            .Append(message.TotalDueCount)
            .Append(' ')
            .Append(dueWord)
            .Append(" due");

        if (message.OverdueCount > 0)
        {
            body.Append(" (")
                .Append(message.OverdueCount)
                .Append(" overdue)");
        }

        body.AppendLine(".");

        if (message.TopTopics.Count > 0)
        {
            body.AppendLine();
            body.AppendLine("Top due topics:");
            foreach (var topic in message.TopTopics)
            {
                var safeName = SanitizeSingleLine(topic.ConceptName);
                body.Append("- ").Append(safeName).Append(" (").Append(topic.DueCount).Append(" due");
                if (topic.OverdueCount > 0)
                {
                    body.Append(", ").Append(topic.OverdueCount).Append(" overdue");
                }

                body.Append(')');

                var contextParts = new[] { topic.Subject, topic.Topic }
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => SanitizeSingleLine(value!))
                    .ToArray();
                if (contextParts.Length > 0)
                {
                    body.Append(" — ").Append(string.Join(" / ", contextParts));
                }

                body.AppendLine();
            }
        }

        body.AppendLine();
        body.Append("Start your review: ").AppendLine(message.ReviewUrl.ToString());
        body.AppendLine();
        body.AppendLine("You are receiving this digest because daily email reminders are enabled in your review settings.");

        return new FormattedReviewReminderEmail(subject, body.ToString());
    }

    private static string SanitizeSingleLine(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
