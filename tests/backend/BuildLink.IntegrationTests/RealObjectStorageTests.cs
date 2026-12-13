using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using BuildLink.Api.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace BuildLink.IntegrationTests;

public sealed class RealObjectStorageTests
{
    [Fact]
    [Trait("Requires", "OptionalS3Encryption")]
    public async Task ServerSideEncryptionIsAppliedWhenConfigured()
    {
        var endpoint = Environment.GetEnvironmentVariable("BUILDLINK_TEST_S3_ENCRYPTION_ENDPOINT");
        if (endpoint is null) return;
        const string access = "buildlinktest"; const string secret = "local-test-only-secret";
        var bucket = "buildlink-test-" + Guid.NewGuid().ToString("N");
        using var client = new AmazonS3Client(new BasicAWSCredentials(access, secret), new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["ObjectStorage:Endpoint"] = endpoint, ["ObjectStorage:Bucket"] = bucket, ["ObjectStorage:AccessKey"] = access,
                ["ObjectStorage:SecretKey"] = secret, ["ObjectStorage:DeletionMode"] = "AllVersions", ["ObjectStorage:Encryption"] = "AES256"
            }).Build();
            var storage = new S3ObjectStorage(configuration, new TestEnvironment());
            await using var content = new MemoryStream("test content"u8.ToArray());
            await storage.PutAsync("test/encrypted", content, "text/plain", CancellationToken.None);
            var metadata = await client.GetObjectMetadataAsync(bucket, "test/encrypted");
            Assert.Equal(ServerSideEncryptionMethod.AES256, metadata.ServerSideEncryptionMethod);
            await storage.DeleteAsync("test/encrypted", CancellationToken.None);
        }
        finally { await client.DeleteBucketAsync(bucket); }
    }
    [Fact]
    [Trait("Requires", "OptionalS3Service")]
    public async Task VersionedObjectsAreRemovedWithoutDeletingNeighbourKeysWhenConfigured()
    {
        var endpoint = Environment.GetEnvironmentVariable("BUILDLINK_TEST_S3_ENDPOINT");
        if (endpoint is null) return;
        const string access = "buildlinktest"; const string secret = "local-test-only-secret";
        var bucket = "buildlink-test-" + Guid.NewGuid().ToString("N");
        using var client = new AmazonS3Client(new BasicAWSCredentials(access, secret), new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        try
        {
            await client.PutBucketVersioningAsync(new PutBucketVersioningRequest { BucketName = bucket, VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled } });
            await client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = "test/file", ContentBody = "first" });
            await client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = "test/file", ContentBody = "second" });
            await client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = "test/file-neighbour", ContentBody = "keep" });
            await client.DeleteObjectAsync(bucket, "test/file");
            var before = await client.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket, Prefix = "test/file" });
            Assert.True(before.Versions.Count(x => x.Key == "test/file") >= 3);
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["ObjectStorage:Endpoint"] = endpoint, ["ObjectStorage:Bucket"] = bucket, ["ObjectStorage:AccessKey"] = access,
                ["ObjectStorage:SecretKey"] = secret, ["ObjectStorage:DeletionMode"] = "AllVersions"
            }).Build();
            var storage = new S3ObjectStorage(configuration, new TestEnvironment());
            Assert.True(storage.IsConfigured);
            await storage.DeleteAsync("test/file", CancellationToken.None);
            var after = await client.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket, Prefix = "test/file" });
            Assert.DoesNotContain(after.Versions, x => x.Key == "test/file");
            Assert.Contains(after.Versions, x => x.Key == "test/file-neighbour");
            await storage.DeleteAsync("test/file-neighbour", CancellationToken.None);
        }
        finally
        {
            // This bucket is newly created for this test and contains no user data.
            var remaining = await client.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket });
            foreach (var version in remaining.Versions ?? []) await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = bucket, Key = version.Key, VersionId = version.VersionId });
            await client.DeleteBucketAsync(bucket);
        }
    }
    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
