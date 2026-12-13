using System.Net;
using System.Net.Sockets;
using BuildLink.Api.Identity;
using Microsoft.Extensions.Configuration;

namespace BuildLink.IntegrationTests;

public sealed class SmtpAccountEmailSenderTests
{
    [Fact]
    public async Task StalledServerTimesOutAndCallerCancellationRemainsCancellation()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Smtp:Host"] = "127.0.0.1", ["Smtp:Port"] = port.ToString(), ["Smtp:Username"] = "test",
            ["Smtp:Password"] = "test", ["Smtp:From"] = "sender@example.invalid", ["Smtp:TimeoutSeconds"] = "1"
        }).Build();
        var sender = new SmtpAccountEmailSender(config);
        Assert.True(sender.IsConfigured);
        await Assert.ThrowsAsync<TimeoutException>(() => sender.SendAsync("recipient@example.invalid", "Example", "Example", CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sender.SendAsync("recipient@example.invalid", "Example", "Example", cancelled.Token));
    }
}
