using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BuildLink.Api.Media;
using Microsoft.Extensions.Configuration;

namespace BuildLink.IntegrationTests;

public sealed class FileScannerTests
{
    [Fact]
    [Trait("Requires", "OptionalRealClamAv")]
    public async Task RealDaemonScansCleanAndStandardTestSignatureWhenConfigured()
    {
        var configuredPort = Environment.GetEnvironmentVariable("BUILDLINK_TEST_CLAMAV_PORT");
        if (configuredPort is null) return;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["MalwareScanner:Host"] = "127.0.0.1", ["MalwareScanner:Port"] = configuredPort
        }).Build();
        var scanner = new ClamAvFileScanner(config);
        Assert.Equal(ScanResult.Clean, await scanner.ScanAsync("BuildLink harmless scan test"u8.ToArray(), CancellationToken.None));
        // Assemble the standard harmless antivirus test string in memory only.
        var sample = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$" + "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!" + "$H+H*";
        Assert.Equal(ScanResult.Infected, await scanner.ScanAsync(Encoding.ASCII.GetBytes(sample), CancellationToken.None));
    }
    [Fact]
    public async Task MissingConfigurationFailsClosed()
    {
        var scanner = new ClamAvFileScanner(new ConfigurationBuilder().Build());
        Assert.False(scanner.IsConfigured);
        Assert.Equal(ScanResult.Unavailable, await scanner.ScanAsync("example"u8.ToArray(), CancellationToken.None));
    }

    [Fact]
    public async Task ScannerDisconnectDoesNotReportClean()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MalwareScanner:Host"] = "127.0.0.1", ["MalwareScanner:Port"] = port.ToString()
            }).Build();
            var scanner = new ClamAvFileScanner(configuration);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var server = Task.Run(async () => { using var client = await listener.AcceptTcpClientAsync(timeout.Token); }, timeout.Token);
            var result = await scanner.ScanAsync("example"u8.ToArray(), timeout.Token);
            await server;
            Assert.Equal(ScanResult.Unavailable, result);
        }
        finally { listener.Stop(); }
    }

    [Theory]
    [InlineData("stream: OK\0", ScanResult.Clean)]
    [InlineData("stream: Test-Signature FOUND\0", ScanResult.Infected)]
    [InlineData("stream: ERROR\0", ScanResult.Unavailable)]
    [InlineData("stream: OK", ScanResult.Unavailable)]
    public async Task StreamsBytesAndRequiresRecognizedCompleteResponse(string reply, ScanResult expected)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MalwareScanner:Host"] = "127.0.0.1", ["MalwareScanner:Port"] = port.ToString()
            }).Build();
            var scanner = new ClamAvFileScanner(configuration);
            var bytes = Enumerable.Range(0, 100000).Select(i => (byte)(i % 251)).ToArray();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var server = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync(timeout.Token);
                await using var stream = client.GetStream();
                var command = new byte[10];
                await stream.ReadExactlyAsync(command, timeout.Token);
                Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
                await using var payload = new MemoryStream();
                var header = new byte[4];
                while (true)
                {
                    await stream.ReadExactlyAsync(header, timeout.Token);
                    var size = BinaryPrimitives.ReadInt32BigEndian(header);
                    if (size == 0) break;
                    Assert.InRange(size, 1, 65536);
                    var chunk = new byte[size];
                    await stream.ReadExactlyAsync(chunk, timeout.Token);
                    await payload.WriteAsync(chunk, timeout.Token);
                }
                Assert.Equal(bytes, payload.ToArray());
                await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), timeout.Token);
            }, timeout.Token);
            var result = await scanner.ScanAsync(bytes, timeout.Token);
            await server;
            Assert.Equal(expected, result);
        }
        finally { listener.Stop(); }
    }
}
