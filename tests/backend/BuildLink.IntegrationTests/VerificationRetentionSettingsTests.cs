using BuildLink.Api.Verification;
using Microsoft.Extensions.Configuration;

namespace BuildLink.IntegrationTests;

public sealed class VerificationRetentionSettingsTests
{
    [Theory]
    [InlineData(null, null, false, null)]
    [InlineData("true", "90", true, 90)]
    [InlineData("true", "not-a-number", true, null)]
    [InlineData("true", "0", true, null)]
    [InlineData("invalid", "90", false, 90)]
    public void InvalidSettingsNeverProduceAnEnabledPeriod(string? enabled, string? days, bool requested, int? expectedDays)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["VerificationRetention:Enabled"] = enabled, ["VerificationRetention:Days"] = days
        }).Build();
        var settings = VerificationRetentionSettings.Read(configuration);
        Assert.Equal(requested, settings.Requested); Assert.Equal(expectedDays, settings.Days);
    }
}
