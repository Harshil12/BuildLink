using System.Net.Mail;

namespace BuildLink.Api.Identity;

// Local Mailpit transport only. Production email transport must be configured separately.
public sealed class DevelopmentEmailSender(IConfiguration configuration) : IAccountEmailSender
{
    public bool IsConfigured => configuration["DevelopmentMail:Host"] is "localhost" or "127.0.0.1" or "mailpit";

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        var host = configuration["DevelopmentMail:Host"];
        if (host is not ("localhost" or "127.0.0.1" or "mailpit"))
            throw new InvalidOperationException("A local Mailpit host must be configured.");

        using var message = new MailMessage("buildlink@example.invalid", recipient)
        {
            Subject = subject,
            Body = body
        };
        var port = configuration.GetValue("DevelopmentMail:Port", 1025);
        if (port is < 1 or > 65535) throw new InvalidOperationException("Development mail port is invalid.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var client = new SmtpClient(host, port);
        await client.SendMailAsync(message, timeout.Token);
    }
}
