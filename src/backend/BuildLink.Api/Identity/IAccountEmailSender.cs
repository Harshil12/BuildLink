namespace BuildLink.Api.Identity;

public interface IAccountEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken);
}
