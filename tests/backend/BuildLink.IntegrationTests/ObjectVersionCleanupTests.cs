using System.Reflection;
using Amazon.S3;
using Amazon.S3.Model;
using BuildLink.Api.Media;

namespace BuildLink.IntegrationTests;

public sealed class ObjectVersionCleanupTests
{
    [Fact]
    public async Task RemovesEveryVersionAndMarkerWithoutTouchingPrefixNeighbours()
    {
        var client = DispatchProxy.Create<IAmazonS3, S3Proxy>();
        var fake = (S3Proxy)(object)client;
        fake.Batches.Enqueue([new S3ObjectVersion { Key = "file", VersionId = "one" }, new S3ObjectVersion { Key = "file", VersionId = "marker", IsDeleteMarker = true }]);
        fake.Batches.Enqueue([new S3ObjectVersion { Key = "file", VersionId = "older" }, new S3ObjectVersion { Key = "file-extra", VersionId = "other" }]);
        fake.Batches.Enqueue([new S3ObjectVersion { Key = "file-extra", VersionId = "other" }]);
        await ObjectVersionCleanup.RemoveAllAsync(client, "private", "file", CancellationToken.None);
        Assert.Equal(new[] { "one", "marker", "older" }, fake.Deleted.Select(x => x.VersionId));
        Assert.All(fake.Deleted, item => { Assert.Equal("file", item.Key); Assert.Equal("private", item.BucketName); });
        Assert.Equal(3, fake.ListCalls);
    }

    [Fact]
    public async Task RefusesToLoopWhenProviderKeepsReturningRemovedVersion()
    {
        var client = DispatchProxy.Create<IAmazonS3, S3Proxy>();
        var fake = (S3Proxy)(object)client;
        fake.Batches.Enqueue([new S3ObjectVersion { Key = "file", VersionId = "one" }]);
        fake.Batches.Enqueue([new S3ObjectVersion { Key = "file", VersionId = "one" }]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ObjectVersionCleanup.RemoveAllAsync(client, "private", "file", CancellationToken.None));
        Assert.Single(fake.Deleted);
    }

    public class S3Proxy : DispatchProxy
    {
        public Queue<List<S3ObjectVersion>> Batches { get; } = new();
        public List<DeleteObjectRequest> Deleted { get; } = [];
        public int ListCalls { get; private set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == nameof(IAmazonS3.ListVersionsAsync))
            {
                var request = Assert.IsType<ListVersionsRequest>(args![0]);
                Assert.Equal("file", request.Prefix); Assert.Equal(1000, request.MaxKeys);
                ListCalls++;
                return Task.FromResult(new ListVersionsResponse { Versions = Batches.Dequeue() });
            }
            if (method?.Name == nameof(IAmazonS3.DeleteObjectAsync))
            {
                Deleted.Add(Assert.IsType<DeleteObjectRequest>(args![0]));
                return Task.FromResult(new DeleteObjectResponse());
            }
            throw new NotSupportedException(method?.Name);
        }
    }
}
