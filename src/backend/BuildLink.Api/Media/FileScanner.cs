using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace BuildLink.Api.Media;

public enum ScanResult { Clean, Infected, Unavailable }
public interface IFileScanner
{
    bool IsConfigured { get; }
    Task<ScanResult> ScanAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct);
}

public sealed class ClamAvFileScanner(IConfiguration configuration) : IFileScanner
{
    private string? Host => configuration["MalwareScanner:Host"];
    private int Port => configuration.GetValue("MalwareScanner:Port", 3310);
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;

    public async Task<ScanResult> ScanAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct)
    {
        if (!IsConfigured) return ScanResult.Unavailable;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(Host!, Port, timeout.Token);
            await using var stream = client.GetStream();
            await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);
            var header = new byte[4];
            for (var offset = 0; offset < bytes.Length;)
            {
                var size = Math.Min(65536, bytes.Length - offset);
                BinaryPrimitives.WriteInt32BigEndian(header, size);
                await stream.WriteAsync(header, timeout.Token);
                await stream.WriteAsync(bytes.Slice(offset, size), timeout.Token);
                offset += size;
            }
            Array.Clear(header);
            await stream.WriteAsync(header, timeout.Token);
            var buffer = new byte[4096];
            var used = 0;
            while (used < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(used), timeout.Token);
                if (read == 0) break;
                used += read;
                if (Array.IndexOf(buffer, (byte)0, 0, used) >= 0) break;
            }
            var terminator = Array.IndexOf(buffer, (byte)0, 0, used);
            if (terminator < 0) return ScanResult.Unavailable;
            var response = Encoding.ASCII.GetString(buffer, 0, terminator);
            if (response == "stream: OK") return ScanResult.Clean;
            if (response.StartsWith("stream: ", StringComparison.Ordinal) && response.EndsWith(" FOUND", StringComparison.Ordinal)) return ScanResult.Infected;
            return ScanResult.Unavailable;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or ArgumentException) { return ScanResult.Unavailable; }
    }
}
