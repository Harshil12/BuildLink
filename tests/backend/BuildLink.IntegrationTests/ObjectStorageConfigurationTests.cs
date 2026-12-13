using BuildLink.Api.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace BuildLink.IntegrationTests;

public sealed class ObjectStorageConfigurationTests
{
    [Theory]
    [InlineData("Production", "", "", false)]
    [InlineData("Production", "AES256", "", true)]
    [InlineData("Production", "aws:kms", "", false)]
    [InlineData("Production", "aws:kms", "key-id", true)]
    [InlineData("Production", "invalid", "", false)]
    [InlineData("Development", "", "", true)]
    public void EncryptionIsRequiredOutsideDevelopment(string environment, string encryption, string keyId, bool expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["ObjectStorage:Endpoint"] = "https://storage.example.invalid", ["ObjectStorage:Bucket"] = "private",
            ["ObjectStorage:AccessKey"] = "test", ["ObjectStorage:SecretKey"] = "test",
            ["ObjectStorage:Encryption"] = encryption, ["ObjectStorage:KmsKeyId"] = keyId,
            ["ObjectStorage:DeletionMode"] = "AllVersions"
        }).Build();
        Assert.Equal(expected, new S3ObjectStorage(config, new TestEnvironment { EnvironmentName = environment }).IsConfigured);
    }

    [Theory]
    [InlineData("Production", "", false)]
    [InlineData("Production", "Current", false)]
    [InlineData("Production", "AllVersions", true)]
    [InlineData("Development", "", true)]
    [InlineData("Development", "Current", true)]
    [InlineData("Development", "invalid", false)]
    public void ProductionRequiresExplicitVersionCleanup(string environment, string deletionMode, bool expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["ObjectStorage:Endpoint"] = "https://storage.example.invalid", ["ObjectStorage:Bucket"] = "private",
            ["ObjectStorage:AccessKey"] = "test", ["ObjectStorage:SecretKey"] = "test", ["ObjectStorage:Encryption"] = "AES256",
            ["ObjectStorage:DeletionMode"] = deletionMode
        }).Build();
        Assert.Equal(expected, new S3ObjectStorage(config, new TestEnvironment { EnvironmentName = environment }).IsConfigured);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
