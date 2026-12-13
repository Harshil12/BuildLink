using BuildLink.Api.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using SkiaSharp;

namespace BuildLink.IntegrationTests;

public sealed class ImageUploadScannerTests
{
    [Fact]
    public void StaticPngCanBeDecodedAsSingleFrame()
    {
        using var bitmap = new SKBitmap(2, 2);
        using var image = SKImage.FromBitmap(bitmap);
        using var bytes = image.Encode(SKEncodedImageFormat.Png, 100);
        using var codec = SKCodec.Create(bytes);
        Assert.InRange(codec.FrameCount, 0, 1);
        using var decoded = SKBitmap.Decode(codec);
        Assert.NotNull(decoded);
    }
    private sealed class TestEnvironment(string name) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "BuildLink";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private sealed class Scanner(bool configured, ScanResult result) : IFileScanner
    {
        public bool IsConfigured => configured;
        public byte[]? Received { get; private set; }
        public Task<ScanResult> ScanAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct) { Received = bytes.ToArray(); return Task.FromResult(result); }
    }

    [Fact]
    public async Task ScannerMustBeAvailableOutsideDevelopmentAndReceivesOriginalBytes()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "image.png");
        var missing = new Scanner(false, ScanResult.Clean);
        Assert.Equal(ScanResult.Unavailable, await ImageUploadScanner.ScanAsync(file, missing, new TestEnvironment("Production"), CancellationToken.None));
        Assert.Equal(ScanResult.Clean, await ImageUploadScanner.ScanAsync(file, missing, new TestEnvironment("Development"), CancellationToken.None));
        var infected = new Scanner(true, ScanResult.Infected);
        Assert.Equal(ScanResult.Infected, await ImageUploadScanner.ScanAsync(file, infected, new TestEnvironment("Production"), CancellationToken.None));
        Assert.Equal(bytes, infected.Received);
        var unavailable = new Scanner(true, ScanResult.Unavailable);
        Assert.Equal(ScanResult.Unavailable, await ImageUploadScanner.ScanAsync(file, unavailable, new TestEnvironment("Development"), CancellationToken.None));
    }
}
