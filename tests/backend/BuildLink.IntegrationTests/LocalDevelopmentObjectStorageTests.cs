using System.Text;
using BuildLink.Api.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace BuildLink.IntegrationTests;

public sealed class LocalDevelopmentObjectStorageTests
{
    private sealed class EnvironmentStub(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "BuildLink";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task LocalStoreRoundTripsAndRejectsUnsafeKeysAndProduction()
    {
        var root = Path.Combine(Path.GetTempPath(), "buildlink-storage-test-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["LocalObjectStorage:Path"] = root }).Build();
        var store = new LocalDevelopmentObjectStorage(config, new EnvironmentStub("Development"));
        var production = new LocalDevelopmentObjectStorage(config, new EnvironmentStub("Production"));
        Assert.True(store.IsConfigured);
        Assert.False(production.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() => production.DeleteAsync("resumes/id", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => store.DeleteAsync("../outside", CancellationToken.None));
        try
        {
            await store.PutAsync("resumes/id", new MemoryStream(Encoding.UTF8.GetBytes("test")), "text/plain", CancellationToken.None);
            await using (var result = await store.GetAsync("resumes/id", CancellationToken.None))
            using (var reader = new StreamReader(result)) Assert.Equal("test", await reader.ReadToEndAsync());
            await Assert.ThrowsAsync<IOException>(() => store.PutAsync("resumes/id", new MemoryStream(), "text/plain", CancellationToken.None));
            await store.DeleteAsync("resumes/id", CancellationToken.None);
            await store.DeleteAsync("resumes/id", CancellationToken.None);
        }
        finally
        {
            var file = Path.Combine(root, "resumes", "id");
            if (File.Exists(file)) File.Delete(file);
            var directory = Path.Combine(root, "resumes");
            if (Directory.Exists(directory)) Directory.Delete(directory);
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
