using System.Net;
using System.Net.Mail;
using PersonalLearning.Application.Notifications;

namespace PersonalLearning.Infrastructure.Notifications;

public sealed record SmtpReviewReminderOptions(
    string Host,
    int Port,
    string FromAddress,
    string? Username,
    string? Password,
    bool EnableSsl = true,
    int TimeoutMilliseconds = 15_000)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            throw new InvalidOperationException("ReviewReminders:Smtp:Host must be configured when ReviewReminders:Enabled is true.");
        }

        if (Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("ReviewReminders:Smtp:Port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(FromAddress) || !MailAddress.TryCreate(FromAddress, out _))
        {
            throw new InvalidOperationException("ReviewReminders:Smtp:FromAddress must be a valid email address.");
        }

        if (TimeoutMilliseconds is < 1_000 or > 60_000)
        {
            throw new InvalidOperationException("ReviewReminders:Smtp:TimeoutMilliseconds must be between 1000 and 60000.");
        }
    }
}

public sealed class SmtpReviewReminderSender : IReviewReminderSender
{
    private readonly SmtpReviewReminderOptions _options;

    public SmtpReviewReminderSender(SmtpReviewReminderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
    }

    public async Task SendAsync(ReviewReminderMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var formatted = ReviewReminderEmailFormatter.Format(message);

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress),
            Subject = formatted.Subject,
            Body = formatted.PlainTextBody,
            IsBodyHtml = false,
        };
        mail.To.Add(new MailAddress(message.RecipientEmail));

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            Timeout = _options.TimeoutMilliseconds,
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            client.Credentials = new NetworkCredential(_options.Username, _options.Password ?? string.Empty);
        }

        await client.SendMailAsync(mail, cancellationToken);
    }
}
