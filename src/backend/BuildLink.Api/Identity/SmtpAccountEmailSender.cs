using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace BuildLink.Api.Identity;

public sealed class SmtpAccountEmailSender(IConfiguration configuration) : IAccountEmailSender
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]) &&
        int.TryParse(configuration["Smtp:Port"], out var port) && port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(configuration["Smtp:Username"]) &&
        !string.IsNullOrWhiteSpace(configuration["Smtp:Password"]) &&
        MailboxAddress.TryParse(configuration["Smtp:From"], out _);

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new InvalidOperationException("SMTP is not configured.");
        var timeoutSeconds = int.TryParse(configuration["Smtp:TimeoutSeconds"], out var configuredTimeout) && configuredTimeout is >= 1 and <= 60
            ? configuredTimeout : 15;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(configuration["Smtp:From"]!));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };
        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(configuration["Smtp:Host"]!, int.Parse(configuration["Smtp:Port"]!),
                SecureSocketOptions.StartTls, timeout.Token);
            await client.AuthenticateAsync(configuration["Smtp:Username"]!, configuration["Smtp:Password"]!, timeout.Token);
            await client.SendAsync(new SmtpSendRequest(message), timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            throw new TimeoutException("SMTP delivery timed out.", ex);
        }
    }
}
