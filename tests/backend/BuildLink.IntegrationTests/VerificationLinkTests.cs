using BuildLink.Api.Identity;
using Xunit;

namespace BuildLink.IntegrationTests;

public sealed class VerificationLinkTests
{
    [Fact]
    public void TokenRoundTripsThroughUrlSafeEncoding()
    {
        const string token = "token+/= with spaces";
        var encoded = VerificationLink.EncodeToken(token);
        Assert.DoesNotContain("+", encoded);
        Assert.DoesNotContain("/", encoded);
        Assert.True(VerificationLink.TryDecodeToken(encoded, out var decoded));
        Assert.Equal(token, decoded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("%%%")]
    public void InvalidTokenIsRejected(string value)
    {
        Assert.False(VerificationLink.TryDecodeToken(value, out _));
    }
}
