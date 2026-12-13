namespace BuildLink.Api.Media;

public static class ImageUploadScanner
{
    // Call only after enforcing the endpoint's file-size limit.
    public static async Task<ScanResult> ScanAsync(IFormFile file, IFileScanner scanner, IWebHostEnvironment environment, CancellationToken ct)
    {
        if (!scanner.IsConfigured) return environment.IsDevelopment() ? ScanResult.Clean : ScanResult.Unavailable;
        await using var input = new MemoryStream();
        await file.CopyToAsync(input, ct);
        return await scanner.ScanAsync(input.ToArray(), ct);
    }
}
