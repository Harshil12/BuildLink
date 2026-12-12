using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace BuildLink.Api.Identity;

/// <summary>Encodes Identity tokens for transport without putting raw token characters in a URL.</summary>
public static class VerificationLink
{
    public static string EncodeToken(string token) =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    public static bool TryDecodeToken(string value, out string token)
    {
        token = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 8192)
            return false;

        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value));
            return token.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
