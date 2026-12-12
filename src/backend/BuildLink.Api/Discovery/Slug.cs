using System.Text.RegularExpressions;
namespace BuildLink.Api.Discovery;
public static partial class Slug
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex Separators();
    public static string Create(string name, Guid id)
    {
        var prefix = Separators().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');
        if (prefix.Length > 70) prefix = prefix[..70].TrimEnd('-');
        if (prefix.Length == 0) prefix = "profile";
        return prefix + "-" + id.ToString("N")[..12];
    }
}
