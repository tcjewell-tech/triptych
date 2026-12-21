using System.Text.RegularExpressions;

namespace Triptych;

internal sealed class LibraryItem
{
    public string Path { get; set; } = "";
    public string? Link { get; set; }
}

internal static partial class WebLinks
{
    public static readonly string[] Defaults =
        ["Verticalwallpapers", "wallpaper", "wallpapers", "WidescreenWallpaper", "LandscapePhotography", "multiwall", "itookapicture"];

    public static string Suggested(Box bounds, bool span) =>
        Community(span ? "multiwall" : bounds.Height > bounds.Width ? "Verticalwallpapers" :
            (double)bounds.Width / bounds.Height > 2 ? "WidescreenWallpaper" : "wallpaper");

    public static string Community(string name) => "https://www.reddit.com/r/" + name + "/";

    [GeneratedRegex(@"^(?:/?r/)?([A-Za-z0-9_]{2,32})/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommunityName();

    public static string Parse(string value, bool allowCommunity = true)
    {
        value = value.Trim();
        var match = CommunityName().Match(value);
        if (allowCommunity && match.Success) return Community(match.Groups[1].Value);
        if (value.Length > 4096 || value.Any(char.IsControl) || value.Contains('\\') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException(allowCommunity
                ? "Enter a community like r/wallpaper or paste an HTTPS link."
                : "Paste a complete HTTPS link to the source page.");
        return uri.AbsoluteUri;
    }

    public static string Caption(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        var path = u.AbsolutePath.Trim('/');
        if (u.Host is "www.reddit.com" or "reddit.com" && path.StartsWith("r/") && path.Count(c => c == '/') == 1)
            return path;
        return u.Host + (path.Length == 0 ? "" : "/" + path);
    }
}
