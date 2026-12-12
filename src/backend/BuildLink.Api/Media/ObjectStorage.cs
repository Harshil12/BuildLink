using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace BuildLink.Api.Media;

public interface IObjectStorage
{
    bool IsConfigured { get; }
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> GetAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed class S3ObjectStorage(IConfiguration configuration, IHostEnvironment environment) : IObjectStorage
{
    private string? Bucket => configuration["ObjectStorage:Bucket"];
    private string? Encryption => configuration["ObjectStorage:Encryption"];
    private string? DeletionMode => configuration["ObjectStorage:DeletionMode"];
    public bool IsConfigured =>
        Uri.TryCreate(configuration["ObjectStorage:Endpoint"], UriKind.Absolute, out var endpoint) &&
        (endpoint.Scheme == Uri.UriSchemeHttps ||
            (environment.IsDevelopment() && endpoint.Scheme == Uri.UriSchemeHttp)) &&
        !string.IsNullOrWhiteSpace(Bucket) &&
        !string.IsNullOrWhiteSpace(configuration["ObjectStorage:AccessKey"]) &&
        !string.IsNullOrWhiteSpace(configuration["ObjectStorage:SecretKey"]) &&
        (Encryption is "AES256" || (Encryption is "aws:kms" && !string.IsNullOrWhiteSpace(configuration["ObjectStorage:KmsKeyId"])) ||
            (environment.IsDevelopment() && string.IsNullOrWhiteSpace(Encryption))) &&
        (DeletionMode == "AllVersions" || (environment.IsDevelopment() && (string.IsNullOrWhiteSpace(DeletionMode) || DeletionMode == "Current")));

    private AmazonS3Client Client()
    {
        if (!IsConfigured) throw new InvalidOperationException("Object storage is not configured.");
        var credentials = new BasicAWSCredentials(configuration["ObjectStorage:AccessKey"], configuration["ObjectStorage:SecretKey"]);
        return new AmazonS3Client(credentials, new AmazonS3Config
        {
            ServiceURL = configuration["ObjectStorage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1"
        });
    }
    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        using var client = Client();
        var request = new PutObjectRequest { BucketName = Bucket, Key = key, InputStream = content, ContentType = contentType };
        if (Encryption == "AES256") request.ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256;
        if (Encryption == "aws:kms") { request.ServerSideEncryptionMethod = ServerSideEncryptionMethod.AWSKMS; request.ServerSideEncryptionKeyManagementServiceKeyId = configuration["ObjectStorage:KmsKeyId"]; }
        await client.PutObjectAsync(request, ct);
    }
    public async Task<Stream> GetAsync(string key, CancellationToken ct)
    {
        using var client = Client();
        using var response = await client.GetObjectAsync(Bucket, key, ct);
        var result = new MemoryStream();
        await response.ResponseStream.CopyToAsync(result, ct);
        result.Position = 0;
        return result;
    }
    public async Task DeleteAsync(string key, CancellationToken ct)
    {
        using var client = Client();
        if (DeletionMode != "AllVersions")
        {
            await client.DeleteObjectAsync(Bucket, key, ct);
            return;
        }
        await ObjectVersionCleanup.RemoveAllAsync(client, Bucket!, key, ct);
    }
}

public static class ObjectVersionCleanup
{
    public static async Task RemoveAllAsync(IAmazonS3 client, string bucket, string key, CancellationToken ct)
    {
        // Keys are generated uniquely and writes are coordinated with cleanup.
        // Re-list from the start after each batch, so deleted page markers cannot
        // cause remaining versions to be skipped. Prefix matches must be exact.
        var removed = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var response = await client.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket, Prefix = key, MaxKeys = 1000 }, ct);
            var versions = (response.Versions ?? []).Where(item => item.Key == key).ToArray();
            if (versions.Length == 0) break;
            foreach (var version in versions)
            {
                if (string.IsNullOrEmpty(version.VersionId)) throw new InvalidOperationException("Object storage returned a version without an identifier.");
                if (!removed.Add(version.VersionId)) throw new InvalidOperationException("Object storage still lists a previously removed version.");
                await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = bucket, Key = key, VersionId = version.VersionId }, ct);
            }
        }
    }
}
