using BuildLink.Api.Administration;
using Microsoft.Extensions.Configuration;

namespace BuildLink.IntegrationTests;

public sealed class SharedRetentionSettingsTests
{
    [Theory]
    [InlineData(null, null, false, null)]
    [InlineData("true", "730", true, 730)]
    [InlineData("true", "bad", true, null)]
    [InlineData("true", "0", true, null)]
    [InlineData("invalid", "90", false, 90)]
    public void RetentionNeedsAnExplicitValidPeriod(string? enabled, string? days, bool requested, int? expectedDays)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["SharedRetention:applications:Enabled"] = enabled, ["SharedRetention:applications:Days"] = days
        }).Build();
        var value = SharedRetentionSettings.Read(config, "applications");
        Assert.Equal(requested, value.Requested); Assert.Equal(expectedDays, value.Days);
        Assert.False(SharedRetentionSettings.Read(config, "audit").Requested);
    }
}
