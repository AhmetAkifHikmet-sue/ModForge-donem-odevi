using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;

namespace ModForge.Platform.Email;

public interface IEmailSender
{
    Task SendAsync(
        string toAddress,
        string subject,
        string bodyText,
        string language = "tr",
        CancellationToken cancellationToken = default);
}

public sealed class LoggingEmailSender(
    PlatformDbContext dbContext,
    IClock clock,
    ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(
        string toAddress,
        string subject,
        string bodyText,
        string language = "tr",
        CancellationToken cancellationToken = default)
    {
        var record = new EmailOutboxRecord
        {
            ToAddress = toAddress,
            Subject = subject,
            BodyText = bodyText,
            Language = language,
            CreatedAtUtc = clock.UtcNow,
            SentAtUtc = clock.UtcNow
        };

        dbContext.EmailOutbox.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("[DEV EMAIL] To: {ToAddress} | Lang: {Language} | Subject: {Subject}",
            toAddress, language, subject);
    }
}

public sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    PlatformDbContext dbContext,
    IClock clock,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(
        string toAddress,
        string subject,
        string bodyText,
        string language = "tr",
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var record = new EmailOutboxRecord
        {
            ToAddress = toAddress,
            Subject = subject,
            BodyText = bodyText,
            Language = language,
            CreatedAtUtc = clock.UtcNow
        };

        try
        {
            using var client = new SmtpClient(settings.Host, settings.Port)
            {
                EnableSsl = settings.UseSsl
            };

            if (!string.IsNullOrWhiteSpace(settings.Username))
            {
                client.Credentials = new NetworkCredential(settings.Username, settings.Password);
            }

            using var message = new MailMessage
            {
                From = new MailAddress(settings.FromAddress, settings.FromName),
                Subject = subject,
                Body = bodyText,
                IsBodyHtml = false
            };
            message.To.Add(toAddress);

            await client.SendMailAsync(message, cancellationToken);
            record.SentAtUtc = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            record.Error = ex.Message.Length > 1900 ? ex.Message[..1900] : ex.Message;
            logger.LogError(ex, "SMTP delivery failed to {ToAddress}.", toAddress);
        }

        dbContext.EmailOutbox.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
